"use client";

import { useCallback, useEffect, useState } from "react";
import { api, ApiError } from "@/services/api";
import { useAuth } from "@/lib/AuthProvider";
import { fmtFecha, fechaIsoAr } from "@/lib/fechas";
import { parseNumero } from "@/lib/numero";
import { IngresoMercaderia, Producto, Proveedor } from "@/types";

interface DetalleForm {
  productoId: string;
  cantidad: string;
  costoUnitario: string;
}

interface IngresoFormData {
  proveedorId: string;
  observaciones: string;
  detalles: DetalleForm[];
}

const emptyDetalle: DetalleForm = { productoId: "", cantidad: "", costoUnitario: "" };

const emptyForm: IngresoFormData = {
  proveedorId: "",
  observaciones: "",
  detalles: [{ ...emptyDetalle }],
};

const fmtMoney = (n: number) => `$${n.toLocaleString("es-AR", { minimumFractionDigits: 2 })}`;

interface FiltrosCompras {
  proveedor: string;
  producto: string;
  fecha: string;
}

const emptyFiltros: FiltrosCompras = {
  proveedor: "",
  producto: "",
  fecha: "",
};

export default function IngresosPage() {
  const { user, tienePermiso } = useAuth();
  // La anulación de compras es exclusiva del Administrador (regla del
  // backend: AdministradorGuard); el alta está disponible para todos los
  // roles autenticados con "productos.consultar" (mismo guard que el
  // backend en IngresosMercaderiaController).
  const esAdmin = user?.rolNombre === "Administrador";
  const [ingresos, setIngresos] = useState<IngresoMercaderia[]>([]);
  const [proveedores, setProveedores] = useState<Proveedor[]>([]);
  const [productos, setProductos] = useState<Producto[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [info, setInfo] = useState<string | null>(null);

  // Alta de ingreso (RF-036)
  const [showForm, setShowForm] = useState(false);
  const [form, setForm] = useState<IngresoFormData>(emptyForm);
  const [saving, setSaving] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);

  // Detalle de un ingreso existente
  const [detalle, setDetalle] = useState<IngresoMercaderia | null>(null);

  // Búsqueda (client-side): se aplica sobre la lista ya cargada, sin cambiar
  // el orden (fecha descendente) ni volver a pedir datos al servidor.
  const [filtros, setFiltros] = useState<FiltrosCompras>(emptyFiltros);
  const [filtrosAplicados, setFiltrosAplicados] = useState<FiltrosCompras>(emptyFiltros);

  const loadIngresos = useCallback(async () => {
    try {
      const data = await api.get<IngresoMercaderia[]>("/api/IngresosMercaderia");
      setIngresos(data);
      setError(null);
    } catch (err) {
      setError(err instanceof Error ? err.message : "Error al cargar las compras");
    } finally {
      setLoading(false);
    }
  }, []);

  // Carga inicial. Fetch encadenado en el efecto: no invocar setState de forma
  // directa dentro del mismo (react-hooks/set-state-in-effect).
  useEffect(() => {
    api
      .get<IngresoMercaderia[]>("/api/IngresosMercaderia")
      .then(setIngresos)
      .catch((err) =>
        setError(err instanceof Error ? err.message : "Error al cargar las compras")
      )
      .finally(() => setLoading(false));
    api
      .get<Proveedor[]>("/api/Proveedores")
      .then(setProveedores)
      .catch(() =>
        setError("No se pudieron cargar los proveedores. Los combos del formulario quedarán vacíos; recargue la página.")
      );
    api
      .get<Producto[]>("/api/Productos")
      .then(setProductos)
      .catch(() =>
        setError("No se pudieron cargar los productos. Los combos del formulario quedarán vacíos; recargue la página.")
      );
  }, []);

  const openCreate = () => {
    setForm(emptyForm);
    setFormError(null);
    setDetalle(null);
    setShowForm(true);
  };

  const closeForm = () => {
    setShowForm(false);
    setForm(emptyForm);
    setFormError(null);
  };

  const addDetalle = () => {
    setForm({ ...form, detalles: [...form.detalles, { ...emptyDetalle }] });
  };

  const removeDetalle = (index: number) => {
    if (form.detalles.length === 1) return;
    setForm({ ...form, detalles: form.detalles.filter((_, i) => i !== index) });
  };

  const updateDetalle = (index: number, patch: Partial<DetalleForm>) => {
    const detalles = form.detalles.map((d, i) => (i === index ? { ...d, ...patch } : d));
    setForm({ ...form, detalles });
  };

  // Relación N:M producto ↔ proveedor: el selector sólo ofrece los productos
  // asociados al proveedor elegido y activos (el backend rechaza los de baja
  // al guardar). `activo !== false`: para Empleado el estado viene en null.
  const productosDelProveedor = form.proveedorId
    ? productos.filter(
        (p) =>
          p.activo !== false &&
          (p.proveedorPrecios ?? []).some(
            (x) => x.proveedorId === Number(form.proveedorId)
          )
      )
    : [];

  // Precio sugerido al elegir un producto: el precio cargado para ese
  // proveedor (> 0) → si no, el costo del producto → si no, vacío.
  // Siempre editable: el precio real lo define la factura del proveedor.
  const precioSugerido = (producto: Producto): string => {
    const par = (producto.proveedorPrecios ?? []).find(
      (x) => x.proveedorId === Number(form.proveedorId)
    );
    if (par?.precioCompra != null && par.precioCompra > 0) return String(par.precioCompra);
    if (producto.costo > 0) return String(producto.costo);
    return "";
  };

  const subtotalLinea = (d: DetalleForm) =>
    Number(d.cantidad || 0) * Number(d.costoUnitario || 0);

  const totalCompra = form.detalles.reduce((acc, d) => acc + subtotalLinea(d), 0);

  // Al cambiar de proveedor cambia el universo de productos: se limpian las
  // selecciones para no arrastrar productos que ya no corresponden.
  const handleProveedorChange = (proveedorId: string) => {
    setForm({
      ...form,
      proveedorId,
      detalles: form.detalles.map((d) => ({ ...d, productoId: "" })),
    });
  };

  const handleSubmit = async () => {
    setFormError(null);

    // Validación de interfaz (no reemplaza la del backend — RNF-051).
    if (!form.proveedorId) return setFormError("El proveedor es requerido.");
    if (form.detalles.length === 0)
      return setFormError("Debe incluir al menos un producto.");

    const detalles: { productoId: number; cantidad: number; costoUnitario: number }[] = [];
    for (const [i, d] of form.detalles.entries()) {
      if (!d.productoId) return setFormError(`Detalle ${i + 1}: seleccione un producto.`);
      const cantidad = parseNumero(d.cantidad);
      if (!Number.isInteger(cantidad) || cantidad <= 0)
        return setFormError(`Detalle ${i + 1}: la cantidad debe ser un entero mayor a cero.`);
      const costo = parseNumero(d.costoUnitario);
      if (Number.isNaN(costo) || costo <= 0)
        return setFormError(`Detalle ${i + 1}: el costo unitario debe ser mayor a cero.`);
      detalles.push({ productoId: Number(d.productoId), cantidad, costoUnitario: costo });
    }

    setSaving(true);
    try {
      await api.post("/api/IngresosMercaderia", {
        proveedorId: Number(form.proveedorId),
        observaciones: form.observaciones.trim() || null,
        detalles,
      });
      setInfo("Compra de mercadería registrada. Stock actualizado correctamente.");
      closeForm();
      await loadIngresos();
      setTimeout(() => setInfo(null), 3000);
    } catch (err) {
      // RF-007 / RNF-034: si el rol de la sesión no tiene "stock.gestionar"
      // el backend responde 403 SIN cuerpo, y el cliente cae al fallback
      // "HTTP error 403" — texto que no explica nada ni aclara que la compra
      // no se registró. Se traduce aquí (solo lectura de status, sin tocar
      // contratos ni validaciones) para que el formulario informe la causa real.
      if (err instanceof ApiError && err.status === 403) {
        setFormError(
          "No tiene permiso para registrar compras. " +
            "La compra NO fue registrada. Contacte al administrador."
        );
      } else {
        setFormError(err instanceof Error ? err.message : "Error al registrar la compra");
      }
    } finally {
      setSaving(false);
    }
  };

  const verDetalle = async (id: number) => {
    setError(null);
    try {
      const data = await api.get<IngresoMercaderia>(`/api/IngresosMercaderia/${id}`);
      setDetalle(data);
    } catch (err) {
      setError(err instanceof Error ? err.message : "Error al cargar el detalle");
    }
  };

  // fmtFecha se importa de @/lib/fechas (zona horaria AR).

  const anularCompra = async (ing: IngresoMercaderia) => {
    if (
      !confirm(
        `¿Anular la compra #${ing.id} de ${ing.proveedorNombre}?\n\n` +
          "Se revertirá el stock incorporado y la compra dejará de computar " +
          "en la cuenta corriente. Esta acción no se puede deshacer."
      )
    ) {
      return;
    }

    const motivo = prompt("Motivo de la anulación (opcional):");
    if (motivo === null) return; // cancelado por el usuario
    // El backend limita el motivo a 200 caracteres: se avisa ANTES de enviar
    // para que el 400 no aparezca después de haber confirmado la anulación.
    let motivoFinal = motivo;
    if (motivoFinal.length > 200) {
      if (!confirm("El motivo supera los 200 caracteres y será truncado. ¿Continuar?")) return;
      motivoFinal = motivoFinal.slice(0, 200);
    }

    setError(null);
    setInfo(null);
    try {
      await api.post(`/api/IngresosMercaderia/${ing.id}/anular`, {
        motivo: motivoFinal.trim() || null,
      });
      setInfo(`Compra #${ing.id} anulada. Se revirtió el stock incorporado.`);
      setDetalle(null);
      await loadIngresos();
      setTimeout(() => setInfo(null), 5000);
    } catch (err) {
      // El backend informa qué producto no alcanza y con cuántas unidades.
      setError(err instanceof Error ? err.message : "Error al anular la compra");
    }
  };

  const handleSearch = () =>
    setFiltrosAplicados({
      proveedor: filtros.proveedor.trim(),
      producto: filtros.producto.trim(),
      fecha: filtros.fecha.trim(),
    });

  const handleClearFilters = () => {
    setFiltros(emptyFiltros);
    setFiltrosAplicados(emptyFiltros);
  };

  // Representaciones posibles de la misma fecha, para que se pueda buscar
  // como "2026-12-07", "2026-12", "07/12/2026", "7/12/2026" o "18:58".
  // Se usa SIEMPRE el día de negocio argentino (el que muestra la tabla),
  // nunca la fecha local del equipo ni la fecha UTC del instante.
  const candidatosFecha = (iso: string): string[] => {
    const [anio, mes, dia] = fechaIsoAr(iso).split("-");
    return [
      `${anio}-${mes}-${dia}`,
      `${dia}/${mes}/${anio}`,
      `${Number(dia)}/${Number(mes)}/${anio}`,
      fmtFecha(iso),
    ].map((s) => s.toLocaleLowerCase());
  };

  // Case-insensitive sobre lo que ya está en memoria: proveedor,
  // producto (detalles) y fecha. Observaciones ya no es criterio de búsqueda.
  const ingresosFiltrados = ingresos.filter((ing) => {
    const f = filtrosAplicados;
    if (
      f.proveedor &&
      !ing.proveedorNombre.toLocaleLowerCase().includes(f.proveedor.toLocaleLowerCase())
    )
      return false;
    if (
      f.producto &&
      !ing.detalles.some((d) =>
        (d.productoNombre ?? "").toLocaleLowerCase().includes(f.producto.toLocaleLowerCase())
      )
    )
      return false;
    if (f.fecha && !candidatosFecha(ing.fecha).some((c) => c.includes(f.fecha.toLocaleLowerCase())))
      return false;
    return true;
  });

  return (
    <div>
      <div className="flex items-center justify-between mb-4">
        <h1 className="text-2xl font-bold text-black">Compras de mercadería</h1>
        {tienePermiso("productos.consultar") && (
          <button
            onClick={openCreate}
            className="bg-blue-600 text-white px-4 py-2 rounded-md hover:bg-blue-700 transition-colors text-sm"
          >
            Nueva compra
          </button>
        )}
      </div>

      {loading && <p className="text-gray-600">Cargando compras...</p>}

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

      {/* Formulario de alta (RF-036 a RF-039) */}
      {showForm && (
        <div className="mb-6 bg-white border border-gray-200 rounded-lg p-4">
          <h2 className="text-lg font-semibold text-gray-800 mb-3">Nueva compra de mercadería</h2>

          {formError && (
            <p className="text-red-600 bg-red-50 border border-red-200 rounded-md p-3 mb-3 text-sm">
              {formError}
            </p>
          )}

          <div className="grid grid-cols-1 md:grid-cols-2 gap-3 mb-4">
            <div>
              <label htmlFor="ing-proveedor" className="block text-sm font-medium text-gray-700 mb-1">
                Proveedor *
              </label>
              <select
                id="ing-proveedor"
                value={form.proveedorId}
                onChange={(e) => handleProveedorChange(e.target.value)}
                className="w-full px-3 py-2 border border-gray-300 rounded-md text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
              >
                <option value="">Seleccionar proveedor</option>
                {proveedores
                  .filter((p) => p.activo !== false)
                  .map((p) => (
                    <option key={p.id} value={p.id}>
                      {p.razonSocial}
                    </option>
                  ))}
              </select>
            </div>
            <div>
              <label htmlFor="ing-obs" className="block text-sm font-medium text-gray-700 mb-1">
                Observaciones
              </label>
              <input
                id="ing-obs"
                type="text"
                maxLength={500}
                value={form.observaciones}
                onChange={(e) => setForm({ ...form, observaciones: e.target.value })}
                className="w-full px-3 py-2 border border-gray-300 rounded-md text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
                placeholder="Ej: Pedido semanal"
              />
            </div>
          </div>

          <p className="text-sm font-medium text-gray-700 mb-2">Productos de la compra *</p>
          <div className="space-y-2 mb-3">
            {form.detalles.map((d, i) => (
              <div key={i} className="flex flex-wrap items-end gap-2 border border-gray-200 rounded-md p-2">
                <div className="flex-1 min-w-48">
                  <label htmlFor={`det-prod-${i}`} className="block text-xs text-gray-600 mb-1">
                    Producto
                  </label>
                  <select
                    id={`det-prod-${i}`}
                    value={d.productoId}
                    disabled={!form.proveedorId}
                    onChange={(e) => {
                      const valor = e.target.value;
                      // Al cambiar de producto se sugiere su precio; si se
                      // reselecciona el mismo, se conserva lo tipeado.
                      if (valor === d.productoId)
                        return updateDetalle(i, { productoId: valor });
                      const prod = productosDelProveedor.find(
                        (p) => String(p.id) === valor
                      );
                      updateDetalle(i, {
                        productoId: valor,
                        costoUnitario: prod ? precioSugerido(prod) : "",
                      });
                    }}
                    className="w-full px-2 py-1.5 border border-gray-300 rounded-md text-sm text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500 disabled:bg-gray-100"
                  >
                    <option value="">
                      {form.proveedorId ? "Seleccionar" : "Elija primero un proveedor"}
                    </option>
                    {productosDelProveedor.map((p) => (
                      <option key={p.id} value={p.id}>
                        {p.nombre} ({p.codigo})
                      </option>
                    ))}
                  </select>
                </div>
                <div className="w-24">
                  <label htmlFor={`det-cant-${i}`} className="block text-xs text-gray-600 mb-1">
                    Cantidad
                  </label>
                  <input
                    id={`det-cant-${i}`}
                    type="number"
                    min={1}
                    step={1}
                    value={d.cantidad}
                    onChange={(e) => updateDetalle(i, { cantidad: e.target.value })}
                    className="w-full px-2 py-1.5 border border-gray-300 rounded-md text-sm text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
                  />
                </div>
                <div className="w-32">
                  <label htmlFor={`det-costo-${i}`} className="block text-xs text-gray-600 mb-1">
                    Costo unitario
                  </label>
                  <input
                    id={`det-costo-${i}`}
                    type="number"
                    min="0.01"
                    step="0.01"
                    value={d.costoUnitario}
                    onChange={(e) => updateDetalle(i, { costoUnitario: e.target.value })}
                    className="w-full px-2 py-1.5 border border-gray-300 rounded-md text-sm text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
                  />
                </div>
                <div className="w-32">
                  <span className="block text-xs text-gray-600 mb-1">Subtotal</span>
                  <span className="block px-2 py-1.5 text-sm font-medium text-gray-900 text-right">
                    {fmtMoney(subtotalLinea(d))}
                  </span>
                </div>
                <button
                  onClick={() => removeDetalle(i)}
                  disabled={form.detalles.length === 1}
                  className="px-2 py-1.5 text-sm text-red-600 hover:text-red-800 disabled:opacity-40"
                  title="Quitar producto de la compra"
                >
                  Quitar
                </button>
              </div>
            ))}
          </div>

          {form.proveedorId && productosDelProveedor.length === 0 && (
            <p className="text-sm text-amber-700 bg-amber-50 border border-amber-200 rounded-md p-2 mb-3">
              Este proveedor todavía no tiene productos asociados. Asócialos desde el apartado
              Productos antes de registrar la compra.
            </p>
          )}

          <button
            onClick={addDetalle}
            className="bg-gray-200 text-gray-700 px-3 py-1.5 rounded-md hover:bg-gray-300 transition-colors text-sm mb-4"
          >
            + Agregar producto
          </button>

          <div className="flex items-center justify-between border-t border-gray-200 pt-3 mb-4">
            <p className="text-sm font-medium text-gray-700">Total de la compra</p>
            <p className="text-lg font-semibold text-gray-900">{fmtMoney(totalCompra)}</p>
          </div>

          <div className="flex gap-2">
            <button
              onClick={handleSubmit}
              disabled={saving}
              className="bg-blue-600 text-white px-4 py-2 rounded-md hover:bg-blue-700 transition-colors text-sm disabled:opacity-50 disabled:cursor-not-allowed"
            >
              {saving ? "Registrando..." : "Registrar compra"}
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

      {/* Detalle de un ingreso */}
      {detalle && (
        <div className="mb-6 bg-white border border-gray-200 rounded-lg p-4">
          <div className="flex items-center justify-between mb-3">
            <h2 className="text-lg font-semibold text-gray-800">
              Compra #{detalle.id} — {detalle.proveedorNombre}
            </h2>
            <button
              onClick={() => setDetalle(null)}
              className="text-sm text-gray-600 hover:text-gray-800"
            >
              Cerrar
            </button>
          </div>
          <p className="text-sm text-gray-600 mb-3">
            {fmtFecha(detalle.fecha)}
            {detalle.observaciones ? ` · ${detalle.observaciones}` : ""}
          </p>

          {detalle.anulada ? (
            <p className="mb-3 text-sm text-red-700 bg-red-50 border border-red-200 rounded-md p-3">
              <span className="font-semibold">Compra anulada</span>
              {detalle.fechaAnulacion ? ` el ${fmtFecha(detalle.fechaAnulacion)}` : ""}.
              {detalle.motivoAnulacion ? ` Motivo: ${detalle.motivoAnulacion}` : ""}
              {" "}El stock fue revertido y ya no computa en la cuenta corriente.
            </p>
          ) : null}
          <div className="overflow-x-auto rounded-lg border border-gray-200">
            <table className="min-w-full divide-y divide-gray-200">
              <thead className="bg-gray-50">
                <tr>
                  <th className="px-3 py-2 text-left text-sm font-semibold text-gray-700">Producto</th>
                  <th className="px-3 py-2 text-right text-sm font-semibold text-gray-700">Cantidad</th>
                  <th className="px-3 py-2 text-right text-sm font-semibold text-gray-700">Costo unitario</th>
                  <th className="px-3 py-2 text-right text-sm font-semibold text-gray-700">Subtotal</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-gray-100">
                {detalle.detalles.map((d, i) => (
                  <tr key={d.id ?? i}>
                    <td className="px-3 py-2 text-sm text-gray-900">{d.productoNombre}</td>
                    <td className="px-3 py-2 text-sm text-gray-900 text-right">{d.cantidad}</td>
                    <td className="px-3 py-2 text-sm text-gray-600 text-right">{fmtMoney(d.costoUnitario)}</td>
                    <td className="px-3 py-2 text-sm text-gray-900 text-right">
                      {fmtMoney(d.cantidad * d.costoUnitario)}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>

          {!detalle.anulada && esAdmin && (
            <div className="flex justify-end mt-3">
              <button
                onClick={() => anularCompra(detalle)}
                className="bg-red-600 text-white px-4 py-1.5 rounded-md hover:bg-red-700 transition-colors text-sm"
              >
                Anular compra
              </button>
            </div>
          )}

          <div className="flex justify-end gap-6 border-t border-gray-200 mt-2 pt-2 px-3">
            <span className="text-sm font-semibold text-gray-700">Total</span>
            <span className="text-sm font-semibold text-gray-900">
              {fmtMoney(
                detalle.detalles.reduce((acc, d) => acc + d.cantidad * d.costoUnitario, 0)
              )}
            </span>
          </div>
        </div>
      )}

      {/* Búsqueda por proveedor, producto y fecha
          (client-side: no cambia el orden ni vuelve a pedir datos) */}
      <div className="mb-6 bg-white border border-gray-200 rounded-lg p-4">
        <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
          <div>
            <label htmlFor="f-compra-proveedor" className="block text-xs font-medium text-gray-600 mb-1">
              Proveedor
            </label>
            <input
              id="f-compra-proveedor"
              type="text"
              value={filtros.proveedor}
              onChange={(e) => setFiltros({ ...filtros, proveedor: e.target.value })}
              onKeyDown={(e) => e.key === "Enter" && handleSearch()}
              className="w-full px-2 py-1.5 border border-gray-300 rounded-md text-sm text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
              placeholder="Buscar por proveedor"
            />
          </div>
          <div>
            <label htmlFor="f-compra-producto" className="block text-xs font-medium text-gray-600 mb-1">
              Producto
            </label>
            <input
              id="f-compra-producto"
              type="text"
              value={filtros.producto}
              onChange={(e) => setFiltros({ ...filtros, producto: e.target.value })}
              onKeyDown={(e) => e.key === "Enter" && handleSearch()}
              className="w-full px-2 py-1.5 border border-gray-300 rounded-md text-sm text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
              placeholder="Buscar por producto"
            />
          </div>
          <div>
            <label htmlFor="f-compra-fecha" className="block text-xs font-medium text-gray-600 mb-1">
              Fecha
            </label>
            <input
              id="f-compra-fecha"
              type="date"
              inputMode="text"
              value={filtros.fecha}
              onChange={(e) => setFiltros({ ...filtros, fecha: e.target.value })}
              onKeyDown={(e) => e.key === "Enter" && handleSearch()}
              className="w-full px-2 py-1.5 border border-gray-300 rounded-md text-sm text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
              placeholder="Ej: 2026-12-07, 07/12/2026 o 18:58"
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

      {!loading && !error && ingresos.length === 0 && (
        <p className="text-gray-600">No hay compras de mercadería registradas.</p>
      )}

      {!loading && ingresos.length > 0 && ingresosFiltrados.length === 0 && (
        <p className="text-gray-600">No hay resultados para la búsqueda.</p>
      )}

      {!loading && ingresosFiltrados.length > 0 && (
        <div className="overflow-x-auto rounded-lg border border-gray-200 bg-white">
          <table className="min-w-full divide-y divide-gray-200">
            <thead className="bg-gray-50">
              <tr>
                <th className="px-3 py-3 text-left text-sm font-semibold text-gray-700">Fecha</th>
                <th className="px-3 py-3 text-left text-sm font-semibold text-gray-700">Proveedor</th>
                <th className="px-3 py-3 text-left text-sm font-semibold text-gray-700">Productos</th>
                <th className="px-3 py-3 text-center text-sm font-semibold text-gray-700">Estado</th>
                <th className="px-3 py-3 text-right text-sm font-semibold text-gray-700">Acciones</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-gray-100">
              {ingresosFiltrados.map((ing) => (
                <tr
                  key={ing.id}
                  className={ing.anulada ? "bg-gray-50 hover:bg-gray-100" : "hover:bg-gray-50"}
                >
                  <td className="px-3 py-2 text-sm text-gray-900">{fmtFecha(ing.fecha)}</td>
                  <td className="px-3 py-2 text-sm text-gray-900">{ing.proveedorNombre}</td>
                  <td className="px-3 py-2 text-sm text-gray-600">
                    {ing.detalles.length > 0
                      ? ing.detalles
                          .map(
                            (d) =>
                              `${d.productoNombre ?? `Producto #${d.productoId}`} ×${d.cantidad}`
                          )
                          .join(" · ")
                      : "—"}
                  </td>
                  <td className="px-3 py-2 text-center text-sm">
                    {ing.anulada ? (
                      <span className="inline-block rounded-full bg-red-100 px-2 py-0.5 text-xs font-medium text-red-700">
                        Anulada
                      </span>
                    ) : (
                      <span className="inline-block rounded-full bg-green-100 px-2 py-0.5 text-xs font-medium text-green-700">
                        Vigente
                      </span>
                    )}
                  </td>
                  <td className="px-3 py-2 text-sm text-right whitespace-nowrap">
                    <button
                      onClick={() => verDetalle(ing.id)}
                      className="text-blue-600 hover:text-blue-800 mr-3"
                    >
                      Ver detalle
                    </button>
                    {!ing.anulada && esAdmin && (
                      <button
                        onClick={() => anularCompra(ing)}
                        className="text-red-600 hover:text-red-800"
                        title="Anular compra (revierte el stock)"
                      >
                        Anular
                      </button>
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </div>
  );
}
