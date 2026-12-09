"use client";

import { useCallback, useEffect, useState } from "react";
import { api } from "@/services/api";
import {
  CuentaCorriente,
  IngresoMercaderia,
  PagoProveedor,
  Producto,
  Proveedor,
} from "@/types";

interface ProveedorFormData {
  razonSocial: string;
  cuit: string;
  telefono: string;
  email: string;
  direccion: string;
}

interface PagoFormData {
  monto: string;
  referencia: string;
  observaciones: string;
  /** "manual" = elegir las compras después; "automatica" = reparto automático. */
  modo: string;
  /** "sistema" = con egreso de caja; "historico" = pago anterior al sistema. */
  origen: string;
}

interface Filtros {
  razonSocial: string;
  cuit: string;
}

const emptyForm: ProveedorFormData = {
  razonSocial: "",
  cuit: "",
  telefono: "",
  email: "",
  direccion: "",
};

const emptyFiltros: Filtros = { razonSocial: "", cuit: "" };

const emptyPago: PagoFormData = {
  monto: "",
  referencia: "",
  observaciones: "",
  modo: "manual",
  origen: "sistema",
};

const fmtMoney = (n: number) => `$${n.toLocaleString("es-AR", { minimumFractionDigits: 2 })}`;

const fmtFecha = (iso: string) => new Date(iso).toLocaleString("es-AR");

/** Sólo la fecha (para la columna "Última compra"). */
const fmtFechaCorta = (iso: string) => new Date(iso).toLocaleDateString("es-AR");

/** Badge del estado de la cuenta (mismos colores que el resto del sistema). */
const estadoCuentaClase = (estado: string) => {
  switch (estado) {
    case "Al día":
      return "bg-green-100 text-green-700";
    case "Con deuda":
      return "bg-red-100 text-red-700";
    case "Pendiente de conciliar":
      return "bg-amber-100 text-amber-700";
    case "Con deuda y sin conciliar":
      return "bg-amber-100 text-red-700";
    default: // "Sin movimientos"
      return "bg-gray-100 text-gray-500";
  }
};

export default function ProveedoresPage() {
  const [proveedores, setProveedores] = useState<Proveedor[]>([]);
  // Catálogo ya existente: se filtra por proveedorPrecios, sin endpoints nuevos.
  const [productos, setProductos] = useState<Producto[]>([]);
  const [productosCargando, setProductosCargando] = useState(true);
  const [productosError, setProductosError] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [info, setInfo] = useState<string | null>(null);

  // Búsqueda (RoadMap §9)
  const [filtros, setFiltros] = useState<Filtros>(emptyFiltros);

  // Alta (RF-032) / modificación (RF-034)
  const [showForm, setShowForm] = useState(false);
  const [editing, setEditing] = useState<Proveedor | null>(null);
  const [form, setForm] = useState<ProveedorFormData>(emptyForm);
  const [saving, setSaving] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);

  // Cuenta corriente de proveedores (consulta, pago y conciliación)
  const [cuenta, setCuenta] = useState<CuentaCorriente | null>(null);
  const [cuentaCargando, setCuentaCargando] = useState(false);
  const [cuentaError, setCuentaError] = useState<string | null>(null);
  const [cuentaInfo, setCuentaInfo] = useState<string | null>(null);
  const [pagoForm, setPagoForm] = useState<PagoFormData>(emptyPago);
  const [pagoGuardando, setPagoGuardando] = useState(false);
  const [pagoAplicando, setPagoAplicando] = useState<number | null>(null);
  const [montosAplicar, setMontosAplicar] = useState<Record<string, string>>({});
  const [aplicarGuardando, setAplicarGuardando] = useState(false);

  // Detalle de una compra desde la cuenta corriente (endpoint existente).
  const [detalleCompra, setDetalleCompra] = useState<IngresoMercaderia | null>(null);
  const [detalleCompraCargando, setDetalleCompraCargando] = useState(false);
  const [detalleCompraError, setDetalleCompraError] = useState<string | null>(null);

  const loadProveedores = useCallback(async () => {
    try {
      const data = await api.get<Proveedor[]>("/api/Proveedores");
      setProveedores(data);
      setError(null);
    } catch (err) {
      setError(err instanceof Error ? err.message : "Error al cargar los proveedores");
    } finally {
      setLoading(false);
    }
  }, []);

  // Carga inicial (RF-033). Fetch encadenado en el efecto: no invocar
  // setState de forma directa dentro del mismo (react-hooks/set-state-in-effect).
  useEffect(() => {
    api
      .get<Proveedor[]>("/api/Proveedores")
      .then(setProveedores)
      .catch((err) =>
        setError(err instanceof Error ? err.message : "Error al cargar los proveedores")
      )
      .finally(() => setLoading(false));
    api
      .get<Producto[]>("/api/Productos")
      .then((data) => {
        setProductos(data);
        setProductosError(null);
      })
      .catch((err) =>
        setProductosError(
          err instanceof Error ? err.message : "Error al cargar los productos"
        )
      )
      .finally(() => setProductosCargando(false));
  }, []);

  const handleSearch = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const params = new URLSearchParams();
      if (filtros.razonSocial.trim()) params.set("razonSocial", filtros.razonSocial.trim());
      if (filtros.cuit.trim()) params.set("cuit", filtros.cuit.trim());
      const qs = params.toString();
      const data = await api.get<Proveedor[]>(
        qs ? `/api/Proveedores/buscar?${qs}` : "/api/Proveedores"
      );
      setProveedores(data);
    } catch (err) {
      setError(err instanceof Error ? err.message : "Error en la búsqueda");
    } finally {
      setLoading(false);
    }
  }, [filtros]);

  const handleClearFilters = useCallback(() => {
    setFiltros(emptyFiltros);
    setLoading(true);
    api
      .get<Proveedor[]>("/api/Proveedores")
      .then(setProveedores)
      .catch((err) =>
        setError(err instanceof Error ? err.message : "Error al cargar los proveedores")
      )
      .finally(() => setLoading(false));
  }, []);

  const openCreate = () => {
    setEditing(null);
    setForm(emptyForm);
    setFormError(null);
    setShowForm(true);
  };

  const openEdit = (proveedor: Proveedor) => {
    setEditing(proveedor);
    setForm({
      razonSocial: proveedor.razonSocial,
      cuit: proveedor.cuit ?? "",
      telefono: proveedor.telefono ?? "",
      email: proveedor.email ?? "",
      direccion: proveedor.direccion ?? "",
    });
    setFormError(null);
    setShowForm(true);
  };

  const closeForm = () => {
    setShowForm(false);
    setEditing(null);
    setForm(emptyForm);
    setFormError(null);
  };

  const handleSubmit = async () => {
    setFormError(null);

    // Validación de interfaz (no reemplaza la del backend — RNF-051).
    if (!form.razonSocial.trim()) return setFormError("La razón social es requerida.");
    if (form.razonSocial.length > 150)
      return setFormError("La razón social no puede exceder 150 caracteres.");
    if (form.cuit.length > 11)
      return setFormError("El CUIT no puede exceder 11 caracteres.");
    if (form.email.trim() && !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(form.email.trim()))
      return setFormError("El email no es válido.");

    setSaving(true);
    try {
      const payload = {
        razonSocial: form.razonSocial.trim(),
        cuit: form.cuit.trim() || null,
        telefono: form.telefono.trim() || null,
        email: form.email.trim() || null,
        direccion: form.direccion.trim() || null,
      };

      if (editing) {
        await api.put(`/api/Proveedores/${editing.id}`, payload);
        setInfo("Proveedor modificado correctamente.");
      } else {
        await api.post("/api/Proveedores", payload);
        setInfo("Proveedor creado correctamente.");
      }

      closeForm();
      await loadProveedores();
      setTimeout(() => setInfo(null), 3000);
    } catch (err) {
      setFormError(err instanceof Error ? err.message : "Error al guardar el proveedor");
    } finally {
      setSaving(false);
    }
  };

  // Baja lógica (RF-035): el backend nunca elimina físicamente.
  const handleDelete = async (proveedor: Proveedor) => {
    if (!confirm(`¿Dar de baja el proveedor "${proveedor.razonSocial}"? Se conservará su información histórica.`)) {
      return;
    }

    setError(null);
    try {
      await api.delete(`/api/Proveedores/${proveedor.id}`);
      setInfo("Proveedor dado de baja correctamente.");
      await loadProveedores();
      setTimeout(() => setInfo(null), 3000);
    } catch (err) {
      setError(err instanceof Error ? err.message : "Error al dar de baja el proveedor");
    }
  };

  // ── Cuenta corriente de proveedores ──────────────────────────────────────

  const abrirCuenta = async (proveedor: Proveedor) => {
    setCuentaCargando(true);
    setCuentaError(null);
    setCuentaInfo(null);
    setDetalleCompra(null);
    setDetalleCompraError(null);
    setPagoForm(emptyPago);
    setPagoAplicando(null);
    setMontosAplicar({});
    try {
      const data = await api.get<CuentaCorriente>(
        `/api/Proveedores/${proveedor.id}/cuenta-corriente`
      );
      setCuenta(data);
    } catch (err) {
      setCuenta(null);
      setCuentaError(err instanceof Error ? err.message : "Error al cargar la cuenta corriente");
    } finally {
      setCuentaCargando(false);
    }
  };

  const cerrarCuenta = () => {
    setCuenta(null);
    setCuentaError(null);
    setCuentaInfo(null);
    setDetalleCompra(null);
    setDetalleCompraError(null);
  };

  const refrescarCuenta = async (proveedorId: number) => {
    try {
      const data = await api.get<CuentaCorriente>(
        `/api/Proveedores/${proveedorId}/cuenta-corriente`
      );
      setCuenta(data);
    } catch (err) {
      setCuentaError(err instanceof Error ? err.message : "Error al actualizar la cuenta corriente");
    }
  };

  // Detalle de compra: reutiliza GET /api/IngresosMercaderia/{id} y se
  // muestra en un modal dentro de esta misma pantalla.
  const verDetalleCompra = async (id: number) => {
    setDetalleCompraCargando(true);
    setDetalleCompraError(null);
    try {
      const data = await api.get<IngresoMercaderia>(`/api/IngresosMercaderia/${id}`);
      setDetalleCompra(data);
    } catch (err) {
      setDetalleCompra(null);
      setDetalleCompraError(
        err instanceof Error ? err.message : "Error al cargar el detalle de la compra"
      );
    } finally {
      setDetalleCompraCargando(false);
    }
  };

  // Productos del proveedor: se deriva del catálogo ya cargado (N:M
  // producto ↔ proveedor con precio de compra), sin consultas nuevas.
  const productosAsociados = cuenta
    ? productos.filter((p) =>
        (p.proveedorPrecios ?? []).some((x) => x.proveedorId === cuenta.proveedorId)
      )
    : [];

  const registrarPago = async () => {
    if (!cuenta) return;
    setCuentaError(null);
    setCuentaInfo(null);

    const monto = Number(pagoForm.monto);
    if (Number.isNaN(monto) || monto <= 0) {
      setCuentaError("El monto del pago debe ser mayor a cero.");
      return;
    }

    setPagoGuardando(true);
    try {
      const esHistorico = pagoForm.origen === "historico";

      const pago = await api.post<PagoProveedor>(`/api/Proveedores/${cuenta.proveedorId}/pagos`, {
        monto,
        referencia: pagoForm.referencia.trim() || null,
        observaciones: pagoForm.observaciones.trim() || null,
        origen: esHistorico ? 1 : 0,
      });

      let mensaje = esHistorico
        ? `Pago histórico #${pago.id} registrado sin movimiento de caja.`
        : "Pago registrado en caja.";
      let mensajeEsError = false;

      // Aplicación automática (Etapa 3): reparte el pago recién creado entre
      // las compras pendientes más antiguas. Sin compras pendientes, el
      // importe queda como crédito sin aplicar.
      if (pagoForm.modo === "automatica") {
        try {
          const data = await api.post<CuentaCorriente>(
            `/api/PagosProveedor/${pago.id}/aplicar-automatica`,
            {}
          );
          const pagoAplicado = data.pagos.find((p) => p.id === pago.id);
          const aplicado = pagoAplicado?.montoAplicado ?? 0;
          const sinAplicar = pagoAplicado?.montoSinAplicar ?? monto;

          const base = esHistorico
            ? `Pago histórico #${pago.id} registrado sin movimiento de caja`
            : `Pago #${pago.id} registrado`;

          mensaje =
            aplicado > 0
              ? `${base}: ${fmtMoney(aplicado)} aplicado(s) a compras y ${fmtMoney(sinAplicar)} como crédito sin aplicar.`
              : esHistorico
                ? `${base} sin compras históricas pendientes: ${fmtMoney(pago.monto)} quedan como crédito sin aplicar.`
                : `Pago #${pago.id} registrado sin compras pendientes: ${fmtMoney(pago.monto)} quedan como crédito sin aplicar.`;
        } catch (aplicarErr) {
          const detalle = `La aplicación automática no pudo completarse (${
            aplicarErr instanceof Error ? aplicarErr.message : "error"
          }). Puede aplicarlo manualmente desde la tabla de pagos.`;
          mensaje = esHistorico
            ? `Pago histórico #${pago.id} registrado sin movimiento de caja. ${detalle}`
            : `Pago #${pago.id} registrado en caja. ${detalle}`;
          // El pago sí se registró, pero la aplicación falló: se informa en el
          // contenedor de error (rojo), no en el de éxito (verde).
          mensajeEsError = true;
        }
      }

      setPagoForm(emptyPago);
      if (mensajeEsError) {
        setCuentaError(mensaje);
      } else {
        setCuentaInfo(mensaje);
      }
      await refrescarCuenta(cuenta.proveedorId);
    } catch (err) {
      setCuentaError(err instanceof Error ? err.message : "Error al registrar el pago");
    } finally {
      setPagoGuardando(false);
    }
  };

  const aplicarPago = async (pagoId: number) => {
    if (!cuenta) return;
    setCuentaError(null);
    setCuentaInfo(null);

    // Sólo se ofrecen las compras VIGENTES y elegibles según el origen del
    // pago: una compra anulada nunca recibe aplicaciones y un pago
    // histórico nunca puede aplicarse a una compra bajo seguimiento.
    const pagoSeleccionado = cuenta.pagos.find((p) => p.id === pagoId);
    const esHistorico = pagoSeleccionado?.origen === 1;
    const comprasElegibles = cuenta.compras.filter(
      (c) => c.estado !== "anulada" && (!esHistorico || c.historica)
    );

    const aplicaciones = comprasElegibles
      .map((c) => ({
        ingresoMercaderiaId: c.id,
        monto: Number(montosAplicar[String(c.id)] || 0),
      }))
      .filter((a) => a.monto > 0);

    if (aplicaciones.length === 0) {
      setCuentaError(
        comprasElegibles.length === 0
          ? "Este pago histórico sólo puede aplicarse a compras históricas y no tiene ninguna pendiente."
          : "Indique el monto a aplicar en al menos una compra."
      );
      return;
    }

    setAplicarGuardando(true);
    try {
      // El backend devuelve la cuenta actualizada y NO crea movimientos de
      // caja nuevos (el egreso ya se registró al crear el pago).
      const data = await api.post<CuentaCorriente>(`/api/PagosProveedor/${pagoId}/aplicar`, {
        aplicaciones,
      });
      setCuenta(data);
      setMontosAplicar({});
      setPagoAplicando(null);
      setCuentaInfo("Pago aplicado a las compras indicadas.");
    } catch (err) {
      setCuentaError(err instanceof Error ? err.message : "Error al aplicar el pago");
    } finally {
      setAplicarGuardando(false);
    }
  };

  return (
    <div>
      <div className="flex items-center justify-between mb-4">
        <h1 className="text-2xl font-bold text-gray-800">Proveedores</h1>
        <button
          onClick={openCreate}
          className="bg-blue-600 text-white px-4 py-2 rounded-md hover:bg-blue-700 transition-colors text-sm"
        >
          Nuevo proveedor
        </button>
      </div>

      {loading && <p className="text-gray-600">Cargando proveedores...</p>}

      {error && (
        <p className="text-red-600 bg-red-50 border border-red-200 rounded-md p-3 mb-4">
          {error}
        </p>
      )}

      {info && (
        <p className="text-green-700 bg-green-50 border border-green-200 rounded-md p-3 mb-4">
          {info}
        </p>
      )}

      {/* Búsqueda (RoadMap §9) */}
      <div className="mb-6 bg-white border border-gray-200 rounded-lg p-4">
        <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
          <div>
            <label htmlFor="f-razonsocial" className="block text-xs font-medium text-gray-600 mb-1">
              Razón social
            </label>
            <input
              id="f-razonsocial"
              type="text"
              value={filtros.razonSocial}
              onChange={(e) => setFiltros({ ...filtros, razonSocial: e.target.value })}
              onKeyDown={(e) => e.key === "Enter" && handleSearch()}
              className="w-full px-2 py-1.5 border border-gray-300 rounded-md text-sm text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
              placeholder="Buscar por razón social"
            />
          </div>
          <div>
            <label htmlFor="f-cuit" className="block text-xs font-medium text-gray-600 mb-1">
              CUIT
            </label>
            <input
              id="f-cuit"
              type="text"
              value={filtros.cuit}
              onChange={(e) => setFiltros({ ...filtros, cuit: e.target.value })}
              onKeyDown={(e) => e.key === "Enter" && handleSearch()}
              className="w-full px-2 py-1.5 border border-gray-300 rounded-md text-sm text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
              placeholder="Buscar por CUIT"
            />
          </div>
        </div>
        <div className="flex gap-2 mt-3">
          <button
            onClick={handleSearch}
            className="bg-blue-600 text-white px-4 py-1.5 rounded-md hover:bg-blue-700 transition-colors text-sm"
          >
            Buscar
          </button>
          <button
            onClick={handleClearFilters}
            className="bg-gray-200 text-gray-700 px-4 py-1.5 rounded-md hover:bg-gray-300 transition-colors text-sm"
          >
            Limpiar
          </button>
        </div>
      </div>

      {/* Formulario alta/modificación (RF-032, RF-034) */}
      {showForm && (
        <div className="mb-6 bg-white border border-gray-200 rounded-lg p-4">
          <h2 className="text-lg font-semibold text-gray-800 mb-3">
            {editing ? "Modificar proveedor" : "Nuevo proveedor"}
          </h2>

          {formError && (
            <p className="text-red-600 bg-red-50 border border-red-200 rounded-md p-3 mb-3 text-sm">
              {formError}
            </p>
          )}

          <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-3">
            <div>
              <label htmlFor="p-razonsocial" className="block text-sm font-medium text-gray-700 mb-1">
                Razón social *
              </label>
              <input
                id="p-razonsocial"
                type="text"
                maxLength={150}
                value={form.razonSocial}
                onChange={(e) => setForm({ ...form, razonSocial: e.target.value })}
                className="w-full px-3 py-2 border border-gray-300 rounded-md text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
              />
            </div>
            <div>
              <label htmlFor="p-cuit" className="block text-sm font-medium text-gray-700 mb-1">
                CUIT
              </label>
              <input
                id="p-cuit"
                type="text"
                maxLength={11}
                value={form.cuit}
                onChange={(e) => setForm({ ...form, cuit: e.target.value })}
                className="w-full px-3 py-2 border border-gray-300 rounded-md text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
              />
            </div>
            <div>
              <label htmlFor="p-telefono" className="block text-sm font-medium text-gray-700 mb-1">
                Teléfono
              </label>
              <input
                id="p-telefono"
                type="text"
                maxLength={20}
                value={form.telefono}
                onChange={(e) => setForm({ ...form, telefono: e.target.value })}
                className="w-full px-3 py-2 border border-gray-300 rounded-md text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
              />
            </div>
            <div>
              <label htmlFor="p-email" className="block text-sm font-medium text-gray-700 mb-1">
                Email
              </label>
              <input
                id="p-email"
                type="email"
                maxLength={150}
                value={form.email}
                onChange={(e) => setForm({ ...form, email: e.target.value })}
                className="w-full px-3 py-2 border border-gray-300 rounded-md text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
              />
            </div>
            <div>
              <label htmlFor="p-direccion" className="block text-sm font-medium text-gray-700 mb-1">
                Dirección
              </label>
              <input
                id="p-direccion"
                type="text"
                maxLength={200}
                value={form.direccion}
                onChange={(e) => setForm({ ...form, direccion: e.target.value })}
                className="w-full px-3 py-2 border border-gray-300 rounded-md text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
              />
            </div>
          </div>

          <div className="flex gap-2 mt-4">
            <button
              onClick={handleSubmit}
              disabled={saving}
              className="bg-blue-600 text-white px-4 py-2 rounded-md hover:bg-blue-700 transition-colors text-sm disabled:opacity-50 disabled:cursor-not-allowed"
            >
              {saving ? "Guardando..." : editing ? "Guardar cambios" : "Crear proveedor"}
            </button>
            <button
              onClick={closeForm}
              disabled={saving}
              className="bg-gray-200 text-gray-700 px-4 py-2 rounded-md hover:bg-gray-300 transition-colors text-sm"
            >
              Cancelar
            </button>
          </div>
        </div>
      )}

      {!loading && !error && proveedores.length === 0 && (
        <p className="text-gray-600">No hay proveedores registrados.</p>
      )}

      {!loading && proveedores.length > 0 && (
        <div className="overflow-x-auto rounded-lg border border-gray-200 bg-white">
          <table className="min-w-full divide-y divide-gray-200">
            <thead className="bg-gray-50">
              <tr>
                <th className="px-3 py-3 text-left text-sm font-semibold text-gray-700">Razón social</th>
                <th className="px-3 py-3 text-left text-sm font-semibold text-gray-700">CUIT</th>
                <th className="px-3 py-3 text-left text-sm font-semibold text-gray-700">Teléfono</th>
                <th className="px-3 py-3 text-left text-sm font-semibold text-gray-700">Email</th>
                <th className="px-3 py-3 text-left text-sm font-semibold text-gray-700">Dirección</th>
                <th className="px-3 py-3 text-center text-sm font-semibold text-gray-700">Estado</th>
                <th className="px-3 py-3 text-right text-sm font-semibold text-gray-700">
                  Saldo pendiente
                </th>
                <th className="px-3 py-3 text-center text-sm font-semibold text-gray-700">
                  Estado de cuenta
                </th>
                <th className="px-3 py-3 text-left text-sm font-semibold text-gray-700">
                  Última compra
                </th>
                <th className="px-3 py-3 text-right text-sm font-semibold text-gray-700">Acciones</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-gray-100">
              {proveedores.map((proveedor) => (
                <tr key={proveedor.id} className="hover:bg-gray-50">
                  <td className="px-3 py-2 text-sm text-gray-900">{proveedor.razonSocial}</td>
                  <td className="px-3 py-2 text-sm text-gray-600 font-mono">{proveedor.cuit || "—"}</td>
                  <td className="px-3 py-2 text-sm text-gray-600">{proveedor.telefono || "—"}</td>
                  <td className="px-3 py-2 text-sm text-gray-600">{proveedor.email || "—"}</td>
                  <td className="px-3 py-2 text-sm text-gray-600">{proveedor.direccion || "—"}</td>
                  <td className="px-3 py-2 text-center text-sm">
                    <span
                      className={`inline-block rounded-full px-2 py-0.5 text-xs font-medium ${
                        proveedor.activo
                          ? "bg-green-100 text-green-700"
                          : "bg-gray-100 text-gray-500"
                      }`}
                    >
                      {proveedor.activo ? "Activo" : "Baja"}
                    </span>
                  </td>
                  <td className="px-3 py-2 text-sm text-right text-gray-900">
                    {fmtMoney(proveedor.saldoPendiente)}
                  </td>
                  <td className="px-3 py-2 text-center text-sm">
                    <span
                      className={`inline-block rounded-full px-2 py-0.5 text-xs font-medium ${estadoCuentaClase(proveedor.estadoCuenta)}`}
                    >
                      {proveedor.estadoCuenta}
                    </span>
                  </td>
                  <td className="px-3 py-2 text-sm text-gray-600">
                    {proveedor.fechaUltimaCompra
                      ? fmtFechaCorta(proveedor.fechaUltimaCompra)
                      : "Sin compras"}
                  </td>
                  <td className="px-3 py-2 text-sm text-right whitespace-nowrap">
                    <button
                      onClick={() => abrirCuenta(proveedor)}
                      className="text-emerald-600 hover:text-emerald-800 mr-3"
                    >
                      Cuenta corriente
                    </button>
                    <button
                      onClick={() => openEdit(proveedor)}
                      className="text-blue-600 hover:text-blue-800 mr-3"
                    >
                      Editar
                    </button>
                    {proveedor.activo && (
                      <button
                        onClick={() => handleDelete(proveedor)}
                        className="text-red-600 hover:text-red-800"
                      >
                        Dar de baja
                      </button>
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {/* Cuenta corriente del proveedor */}
      {cuentaCargando && <p className="text-gray-600">Cargando cuenta corriente...</p>}

      {cuenta && (
        <div className="mt-6 bg-white border border-gray-200 rounded-lg p-4">
          <div className="flex items-center justify-between mb-3">
            <h2 className="text-lg font-semibold text-gray-800">
              Cuenta corriente — {cuenta.proveedorNombre}
            </h2>
            <button
              onClick={cerrarCuenta}
              className="text-sm text-gray-600 hover:text-gray-800"
            >
              Cerrar
            </button>
          </div>

          {cuentaError && (
            <p className="text-red-600 bg-red-50 border border-red-200 rounded-md p-3 mb-3 text-sm">
              {cuentaError}
            </p>
          )}

          {cuentaInfo && (
            <p className="text-green-700 bg-green-50 border border-green-200 rounded-md p-3 mb-3 text-sm">
              {cuentaInfo}
            </p>
          )}

          {!cuenta.fechaInicioSeguimiento && (
            <p className="text-amber-800 bg-amber-50 border border-amber-200 rounded-md p-3 mb-3 text-sm">
              El seguimiento de pagos todavía no está activado: todas las compras se muestran como
              &laquo;sin información de pago&raquo; y ninguna entra en el saldo confirmado.
            </p>
          )}

          {/* Resumen: saldo confirmado vs. bloques aparte */}
          <div className="grid grid-cols-1 md:grid-cols-3 gap-3 mb-4">
            <div className="border border-blue-200 bg-blue-50 rounded-md p-3">
              <p className="text-xs text-blue-700 font-medium">Saldo confirmado</p>
              <p className="text-lg font-semibold text-blue-800">
                {fmtMoney(cuenta.saldoConfirmado)}
              </p>
              <p className="text-xs text-blue-600">
                Compras bajo seguimiento menos lo aplicado
              </p>
            </div>
            <div className="border border-gray-200 bg-gray-50 rounded-md p-3">
              <p className="text-xs text-gray-600 font-medium">Total compras bajo seguimiento</p>
              <p className="text-lg font-semibold text-gray-800">
                {fmtMoney(cuenta.totalComprasSeguimiento)}
              </p>
              <p className="text-xs text-gray-500">
                Pagado aplicado: {fmtMoney(cuenta.pagadoAplicadoSeguimiento)}
              </p>
            </div>
            <div className="border border-purple-200 bg-purple-50 rounded-md p-3">
              <p className="text-xs text-purple-700 font-medium">Crédito sin aplicar</p>
              <p className="text-lg font-semibold text-purple-800">
                {fmtMoney(cuenta.creditoSinAplicar)}
              </p>
              <p className="text-xs text-purple-600">Pagos a cuenta aún no conciliados</p>
            </div>
            <div className="border border-amber-200 bg-amber-50 rounded-md p-3">
              <p className="text-xs text-amber-700 font-medium">
                Importe histórico no conciliado
              </p>
              <p className="text-lg font-semibold text-amber-800">
                {fmtMoney(cuenta.historicoNoConciliado)}
              </p>
              <p className="text-xs text-amber-600">
                Compras antiguas sin pagos — no es deuda confirmada
              </p>
            </div>
            <div className="border border-amber-200 bg-amber-50 rounded-md p-3">
              <p className="text-xs text-amber-700 font-medium">
                Saldo restante de históricas conciliadas
              </p>
              <p className="text-lg font-semibold text-amber-800">
                {fmtMoney(cuenta.historicoSaldoRestante)}
              </p>
              <p className="text-xs text-amber-600">
                Lo que falta de pagar de las antiguas ya abonadas
              </p>
            </div>
            <div className="border border-gray-200 bg-white rounded-md p-3">
              <p className="text-xs text-gray-600 font-medium">Fecha de activación</p>
              <p className="text-sm font-semibold text-gray-800">
                {cuenta.fechaInicioSeguimiento
                  ? fmtFecha(cuenta.fechaInicioSeguimiento)
                  : "Sin definir"}
              </p>
              <p className="text-xs text-gray-500">Corte del seguimiento de pagos</p>
            </div>
          </div>

          {/* Productos asociados: datos del catálogo ya cargado (RF-036/039) */}
          <h3 className="text-base font-semibold text-gray-800 mb-2">
            Productos asociados
          </h3>
          {productosCargando ? (
            <p className="text-sm text-gray-600 mb-4">Cargando productos...</p>
          ) : productosError ? (
            <p className="text-red-600 bg-red-50 border border-red-200 rounded-md p-3 mb-4 text-sm">
              {productosError}
            </p>
          ) : productosAsociados.length === 0 ? (
            <p className="text-sm text-gray-600 mb-4">
              No hay productos asociados a este proveedor.
            </p>
          ) : (
            <div className="overflow-x-auto mb-4">
              <table className="min-w-full divide-y divide-gray-200">
                <thead className="bg-gray-50">
                  <tr>
                    <th className="px-3 py-2 text-left text-sm font-semibold text-gray-700">Código</th>
                    <th className="px-3 py-2 text-left text-sm font-semibold text-gray-700">Producto</th>
                    <th className="px-3 py-2 text-right text-sm font-semibold text-gray-700">
                      Precio de compra
                    </th>
                    <th className="px-3 py-2 text-right text-sm font-semibold text-gray-700">
                      Stock actual
                    </th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-gray-100">
                  {productosAsociados.map((p) => {
                    const precio = p.proveedorPrecios?.find(
                      (x) => x.proveedorId === cuenta.proveedorId
                    )?.precioCompra;
                    return (
                      <tr key={p.id} className="hover:bg-gray-50">
                        <td className="px-3 py-2 text-sm text-gray-600 font-mono">{p.codigo}</td>
                        <td className="px-3 py-2 text-sm text-gray-900">{p.nombre}</td>
                        <td className="px-3 py-2 text-sm text-gray-700 text-right">
                          {precio == null ? "—" : fmtMoney(precio)}
                        </td>
                        <td className="px-3 py-2 text-sm text-gray-600 text-right">
                          {p.stockActual}
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          )}

          {/* Compras */}
          <h3 className="text-base font-semibold text-gray-800 mb-2">Compras</h3>
          {cuenta.compras.length === 0 ? (
            <p className="text-sm text-gray-600 mb-4">No hay compras registradas.</p>
          ) : (
            <div className="overflow-x-auto mb-4">
              <table className="min-w-full divide-y divide-gray-200">
                <thead className="bg-gray-50">
                  <tr>
                    <th className="px-3 py-2 text-left text-sm font-semibold text-gray-700">#</th>
                    <th className="px-3 py-2 text-left text-sm font-semibold text-gray-700">Fecha</th>
                    <th className="px-3 py-2 text-right text-sm font-semibold text-gray-700">Total</th>
                    <th className="px-3 py-2 text-right text-sm font-semibold text-gray-700">Pagado</th>
                    <th className="px-3 py-2 text-right text-sm font-semibold text-gray-700">Saldo</th>
                    <th className="px-3 py-2 text-left text-sm font-semibold text-gray-700">Estado</th>
                    <th className="px-3 py-2 text-right text-sm font-semibold text-gray-700">
                      Acciones
                    </th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-gray-100">
                  {cuenta.compras.map((c) => (
                    <tr key={c.id} className="hover:bg-gray-50">
                      <td className="px-3 py-2 text-sm text-gray-900 font-mono">{c.id}</td>
                      <td className="px-3 py-2 text-sm text-gray-600">{fmtFecha(c.fecha)}</td>
                      <td className="px-3 py-2 text-sm text-gray-900 text-right">
                        {fmtMoney(c.total)}
                      </td>
                      <td className="px-3 py-2 text-sm text-gray-600 text-right">
                        {c.pagado === null ? "—" : fmtMoney(c.pagado)}
                      </td>
                      <td className="px-3 py-2 text-sm text-gray-900 text-right">
                        {c.saldo === null ? "—" : fmtMoney(c.saldo)}
                      </td>
                      <td className="px-3 py-2 text-sm">
                        <span
                          className={`inline-block rounded-full px-2 py-0.5 text-xs font-medium ${
                            c.estado === "anulada"
                              ? "bg-red-100 text-red-700"
                              : c.estado === "pagada" || c.estado === "histórica — pagada"
                                ? "bg-green-100 text-green-700"
                                : c.estado === "sin información de pago"
                                  ? "bg-gray-100 text-gray-600"
                                  : "bg-amber-100 text-amber-700"
                          }`}
                        >
                          {c.estado}
                        </span>
                      </td>
                      <td className="px-3 py-2 text-sm text-right">
                        <button
                          onClick={() => verDetalleCompra(c.id)}
                          className="text-blue-600 hover:text-blue-800"
                          title="Ver detalle de la compra"
                        >
                          Detalle
                        </button>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}

          {/* Pagos */}
          <h3 className="text-base font-semibold text-gray-800 mb-2">Pagos</h3>
          {cuenta.pagos.length === 0 ? (
            <p className="text-sm text-gray-600 mb-4">Todavía no hay pagos registrados.</p>
          ) : (
            <div className="overflow-x-auto mb-4">
              <table className="min-w-full divide-y divide-gray-200">
                <thead className="bg-gray-50">
                  <tr>
                    <th className="px-3 py-2 text-left text-sm font-semibold text-gray-700">Fecha</th>
                    <th className="px-3 py-2 text-right text-sm font-semibold text-gray-700">Monto</th>
                    <th className="px-3 py-2 text-right text-sm font-semibold text-gray-700">Aplicado</th>
                    <th className="px-3 py-2 text-right text-sm font-semibold text-gray-700">Sin aplicar</th>
                    <th className="px-3 py-2 text-left text-sm font-semibold text-gray-700">Estado</th>
                    <th className="px-3 py-2 text-left text-sm font-semibold text-gray-700">Referencia</th>
                    <th className="px-3 py-2 text-left text-sm font-semibold text-gray-700">Responsable</th>
                    <th className="px-3 py-2 text-right text-sm font-semibold text-gray-700">Acciones</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-gray-100">
                  {cuenta.pagos.map((p) => (
                    <tr key={p.id} className="hover:bg-gray-50">
                      <td className="px-3 py-2 text-sm text-gray-600">{fmtFecha(p.fecha)}</td>
                      <td className="px-3 py-2 text-sm text-gray-900 text-right">
                        {fmtMoney(p.monto)}
                      </td>
                      <td className="px-3 py-2 text-sm text-gray-600 text-right">
                        {fmtMoney(p.montoAplicado)}
                      </td>
                      <td className="px-3 py-2 text-sm text-gray-900 text-right">
                        {fmtMoney(p.montoSinAplicar)}
                      </td>
                      <td className="px-3 py-2 text-sm">
                        <span
                          className={`inline-block rounded-full px-2 py-0.5 text-xs font-medium ${
                            p.estado === "Aplicado"
                              ? "bg-green-100 text-green-700"
                              : p.estado === "Parcialmente aplicado"
                                ? "bg-amber-100 text-amber-700"
                                : "bg-purple-100 text-purple-700"
                          }`}
                        >
                          {p.estado}
                        </span>
                        {p.origen === 1 && (
                          <span className="ml-1 inline-block rounded-full bg-indigo-100 px-2 py-0.5 text-xs font-medium text-indigo-700">
                            Histórico
                          </span>
                        )}
                      </td>
                      <td className="px-3 py-2 text-sm text-gray-600">{p.referencia || "—"}</td>
                      <td className="px-3 py-2 text-sm text-gray-600">{p.usuarioNombre}</td>
                      <td className="px-3 py-2 text-sm text-right">
                        {p.montoSinAplicar > 0 && (
                          <button
                            onClick={() =>
                              setPagoAplicando(pagoAplicando === p.id ? null : p.id)
                            }
                            className="text-blue-600 hover:text-blue-800"
                          >
                            {pagoAplicando === p.id ? "Cancelar" : "Aplicar"}
                          </button>
                        )}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}

          {/* Conciliación de un pago (total o reparto entre compras) */}
          {pagoAplicando !== null &&
            (() => {
              const pago = cuenta.pagos.find((p) => p.id === pagoAplicando);
              if (!pago) return null;

              // Un pago histórico sólo puede aplicarse a compras históricas
              // y nunca a una compra anulada.
              const esHistorico = pago.origen === 1;
              const comprasElegibles = cuenta.compras.filter(
                (c) => c.estado !== "anulada" && (!esHistorico || c.historica)
              );

              return (
                <div className="mb-4 border border-blue-200 bg-blue-50 rounded-md p-3">
                  <p className="text-sm font-medium text-blue-800 mb-2">
                    Aplicar pago #{pago.id} — {fmtMoney(pago.monto)} (disponible:{" "}
                    {fmtMoney(pago.montoSinAplicar)})
                    {esHistorico && (
                      <span className="ml-2 inline-block rounded-full bg-indigo-100 px-2 py-0.5 text-xs font-medium text-indigo-700">
                        Histórico
                      </span>
                    )}
                  </p>
                  <p className="text-xs text-blue-700 mb-2">
                    {esHistorico
                      ? "Este pago es histórico: sólo puede aplicarse a compras anteriores al corte de seguimiento. Toda parte no indicada queda como crédito sin aplicar."
                      : "Indique en qué compras aplica el pago. Toda parte no indicada queda como crédito sin aplicar. Conciliar no genera movimientos de caja nuevos ni toca stock."}
                  </p>
                  {comprasElegibles.length === 0 && (
                    <p className="text-xs text-blue-700 mb-3">
                      No hay compras históricas pendientes: el importe permanece como crédito sin
                      aplicar.
                    </p>
                  )}
                  <div className="space-y-2 mb-3">
                    {comprasElegibles.map((c) => (
                      <div
                        key={c.id}
                        className="flex items-center gap-2 bg-white border border-blue-200 rounded-md px-2 py-1.5"
                      >
                        <span className="text-sm text-gray-700 flex-1">
                          #{c.id} · {fmtFecha(c.fecha)} · total {fmtMoney(c.total)} ·{" "}
                          <span className="text-gray-500">{c.estado}</span>
                        </span>
                        <input
                          id={`ap-${c.id}`}
                          type="number"
                          min="0"
                          step="0.01"
                          placeholder="0"
                          value={montosAplicar[String(c.id)] ?? ""}
                          onChange={(e) =>
                            setMontosAplicar({
                              ...montosAplicar,
                              [String(c.id)]: e.target.value,
                            })
                          }
                          className="w-32 px-2 py-1 border border-gray-300 rounded-md text-sm text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
                        />
                      </div>
                    ))}
                  </div>
                  <div className="flex gap-2">
                    <button
                      onClick={() => aplicarPago(pago.id)}
                      disabled={aplicarGuardando}
                      className="bg-blue-600 text-white px-4 py-1.5 rounded-md hover:bg-blue-700 transition-colors text-sm disabled:opacity-50"
                    >
                      {aplicarGuardando ? "Aplicando..." : "Aplicar pago"}
                    </button>
                    <button
                      onClick={() => {
                        setPagoAplicando(null);
                        setMontosAplicar({});
                      }}
                      className="bg-gray-200 text-gray-700 px-4 py-1.5 rounded-md hover:bg-gray-300 transition-colors text-sm"
                    >
                      Cancelar
                    </button>
                  </div>
                </div>
              );
            })()}

          {/* Registrar un nuevo pago */}
          <div className="border border-gray-200 rounded-md p-3">
            <p className="text-sm font-medium text-gray-800 mb-2">Registrar un pago</p>
            <div className="grid grid-cols-1 md:grid-cols-3 gap-3">
              <div>
                <label htmlFor="pago-monto" className="block text-xs text-gray-600 mb-1">
                  Monto *
                </label>
                <input
                  id="pago-monto"
                  type="number"
                  min="0.01"
                  step="0.01"
                  value={pagoForm.monto}
                  onChange={(e) => setPagoForm({ ...pagoForm, monto: e.target.value })}
                  onKeyDown={(e) => e.key === "Enter" && registrarPago()}
                  className="w-full px-2 py-1.5 border border-gray-300 rounded-md text-sm text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
                  placeholder="Ej: 15000"
                />
              </div>
              <div>
                <label htmlFor="pago-referencia" className="block text-xs text-gray-600 mb-1">
                  Referencia
                </label>
                <input
                  id="pago-referencia"
                  type="text"
                  maxLength={50}
                  value={pagoForm.referencia}
                  onChange={(e) => setPagoForm({ ...pagoForm, referencia: e.target.value })}
                  className="w-full px-2 py-1.5 border border-gray-300 rounded-md text-sm text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
                  placeholder="N° de transferencia o comprobante"
                />
              </div>
              <div>
                <label htmlFor="pago-obs" className="block text-xs text-gray-600 mb-1">
                  Observaciones
                </label>
                <input
                  id="pago-obs"
                  type="text"
                  maxLength={500}
                  value={pagoForm.observaciones}
                  onChange={(e) => setPagoForm({ ...pagoForm, observaciones: e.target.value })}
                  className="w-full px-2 py-1.5 border border-gray-300 rounded-md text-sm text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
                  placeholder="Opcional"
                />
              </div>
              <div>
                <label htmlFor="pago-modo" className="block text-xs text-gray-600 mb-1">
                  Modo de aplicación *
                </label>
                <select
                  id="pago-modo"
                  value={pagoForm.modo}
                  onChange={(e) => setPagoForm({ ...pagoForm, modo: e.target.value })}
                  className="w-full px-2 py-1.5 border border-gray-300 rounded-md text-sm text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
                >
                  <option value="manual">Manual (elegir compras después)</option>
                  <option value="automatica">Automática (compras más antiguas)</option>
                </select>
              </div>
              <div>
                <label htmlFor="pago-origen" className="block text-xs text-gray-600 mb-1">
                  Origen del pago *
                </label>
                <select
                  id="pago-origen"
                  value={pagoForm.origen}
                  onChange={(e) => setPagoForm({ ...pagoForm, origen: e.target.value })}
                  className="w-full px-2 py-1.5 border border-gray-300 rounded-md text-sm text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
                >
                  <option value="sistema">Sistema (genera egreso en caja)</option>
                  <option value="historico">Histórico (anterior al sistema, sin caja)</option>
                </select>
              </div>
            </div>
            <div className="mt-3">
              <button
                onClick={registrarPago}
                disabled={pagoGuardando}
                className="bg-emerald-600 text-white px-4 py-1.5 rounded-md hover:bg-emerald-700 transition-colors text-sm disabled:opacity-50"
              >
                {pagoGuardando ? "Registrando..." : "Registrar pago"}
              </button>
              <span className="ml-3 text-xs text-gray-500">
                Requiere caja abierta cuando el origen es Sistema. Los pagos
                históricos se registran sin movimiento de caja. En modo
                automático se reparte de la compra más antigua a la más
                reciente y el sobrante queda como crédito.
              </span>
            </div>
          </div>
        </div>
      )}

      {/* Detalle de la compra, en un modal de esta misma pantalla */}
      {detalleCompraCargando && (
        <p className="text-gray-600 mt-4">Cargando detalle de la compra...</p>
      )}
      {detalleCompraError && (
        <p className="text-red-600 bg-red-50 border border-red-200 rounded-md p-3 mt-4 text-sm">
          {detalleCompraError}
        </p>
      )}
      {detalleCompra && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/40 p-4">
          <div className="w-full max-w-2xl rounded-lg bg-white p-5 shadow-lg">
            <div className="flex items-center justify-between mb-3">
              <h2 className="text-lg font-semibold text-gray-800">
                Compra #{detalleCompra.id} — {detalleCompra.proveedorNombre}
              </h2>
              <button
                onClick={() => setDetalleCompra(null)}
                className="text-sm text-gray-600 hover:text-gray-800"
              >
                Cerrar
              </button>
            </div>
            <p className="text-sm text-gray-600 mb-3">
              {fmtFecha(detalleCompra.fecha)}
              {detalleCompra.anulada ? " · Compra anulada" : ""}
              {detalleCompra.motivoAnulacion
                ? ` · Motivo: ${detalleCompra.motivoAnulacion}`
                : ""}
            </p>
            <div className="overflow-x-auto">
              <table className="min-w-full divide-y divide-gray-200">
                <thead className="bg-gray-50">
                  <tr>
                    <th className="px-3 py-2 text-left text-sm font-semibold text-gray-700">
                      Producto
                    </th>
                    <th className="px-3 py-2 text-right text-sm font-semibold text-gray-700">
                      Cantidad
                    </th>
                    <th className="px-3 py-2 text-right text-sm font-semibold text-gray-700">
                      Costo unitario
                    </th>
                    <th className="px-3 py-2 text-right text-sm font-semibold text-gray-700">
                      Subtotal
                    </th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-gray-100">
                  {detalleCompra.detalles.map((d, i) => (
                    <tr key={d.id ?? i}>
                      <td className="px-3 py-2 text-sm text-gray-900">
                        {d.productoNombre ?? `#${d.productoId}`}
                      </td>
                      <td className="px-3 py-2 text-sm text-gray-600 text-right">{d.cantidad}</td>
                      <td className="px-3 py-2 text-sm text-gray-600 text-right">
                        {fmtMoney(d.costoUnitario)}
                      </td>
                      <td className="px-3 py-2 text-sm text-gray-900 text-right">
                        {fmtMoney(d.cantidad * d.costoUnitario)}
                      </td>
                    </tr>
                  ))}
                </tbody>
                <tfoot>
                  <tr className="bg-gray-50">
                    <td colSpan={3} className="px-3 py-2 text-sm font-semibold text-gray-700 text-right">
                      Total
                    </td>
                    <td className="px-3 py-2 text-sm font-bold text-gray-900 text-right">
                      {fmtMoney(
                        detalleCompra.detalles.reduce(
                          (sum, d) => sum + d.cantidad * d.costoUnitario,
                          0
                        )
                      )}
                    </td>
                  </tr>
                </tfoot>
              </table>
            </div>
            {detalleCompra.observaciones && (
              <p className="text-sm text-gray-600 mt-3">
                Observaciones: {detalleCompra.observaciones}
              </p>
            )}
          </div>
        </div>
      )}
    </div>
  );
}
