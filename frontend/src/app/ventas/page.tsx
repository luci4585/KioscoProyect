"use client";

import { useCallback, useEffect, useMemo, useRef, useState, type KeyboardEvent as ReactKeyboardEvent } from "react";
import { api } from "@/services/api";
import { useAuth } from "@/lib/AuthProvider";
import { fmtFecha } from "@/lib/fechas";
import { Producto, Venta } from "@/types";

interface DetalleForm {
  productoId: string;
  cantidad: string;
  /** Datos del producto al seleccionarlo (precio y stock para cálculos y validación). */
  producto?: Producto;
}

interface VentaFormData {
  metodoPago: string;
  detalles: DetalleForm[];
}

const METODOS_PAGO = ["Efectivo", "Débito", "Crédito", "Transferencia"]; // RF-044

const emptyDetalle: DetalleForm = { productoId: "", cantidad: "" };

const emptyForm: VentaFormData = {
  metodoPago: "Efectivo",
  detalles: [{ ...emptyDetalle }],
};

const fmtMoney = (n: number) => `$${n.toLocaleString("es-AR", { minimumFractionDigits: 2 })}`;

interface FiltrosVentas {
  numero: string;
  vendedor: string;
  pago: string;
  // "" = todas; "vigentes" = no anuladas; "anuladas" = anuladas (RF-050).
  estado: string;
}

const emptyFiltros: FiltrosVentas = { numero: "", vendedor: "", pago: "", estado: "" };

const etiquetaProducto = (p: Producto) => `${p.nombre} (${p.codigo})`;

/** Combobox de una línea: texto + desplegable de coincidencias en un solo control. */
function ComboboxProducto({
  id,
  value,
  onSelect,
}: {
  id: string;
  value: Producto | null;
  onSelect: (producto: Producto) => void;
}) {
  const [texto, setTexto] = useState(value ? etiquetaProducto(value) : "");
  const [consulta, setConsulta] = useState("");
  const [resultados, setResultados] = useState<Producto[]>([]);
  const [abierta, setAbierta] = useState(false);
  const [cargando, setCargando] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [activo, setActivo] = useState(-1);
  const seq = useRef(0);
  const listaId = `${id}-lista`;

  useEffect(() => {
    const q = consulta.trim();
    if (q.length < 2) return;
    const actual = ++seq.current;
    const timer = setTimeout(async () => {
      try {
        const data = await api.get<Producto[]>(
          `/api/Productos/buscar?nombre=${encodeURIComponent(q)}`
        );
        if (actual !== seq.current) return;
        // Nunca se ofrece un producto dado de baja (el backend lo rechazaría
        // al confirmar la venta). `activo !== false`: para Empleado el backend
        // oculta el estado y envía null, que sí debe mostrarse.
        const activos = data.filter((p) => p.activo !== false);
        setResultados(activos);
        setActivo(activos.length ? 0 : -1);
        setError(null);
      } catch {
        if (actual === seq.current) {
          setResultados([]);
          setActivo(-1);
          setError("No se pudo buscar productos.");
        }
      } finally {
        if (actual === seq.current) setCargando(false);
      }
    }, 300);
    return () => clearTimeout(timer);
  }, [consulta]);

  const handleChange = (valor: string) => {
    setTexto(valor);
    setConsulta(valor);
    setAbierta(true);
    setActivo(-1);
    if (valor.trim().length < 2) {
      seq.current += 1;
      setResultados([]);
      setCargando(false);
      setError(null);
    } else {
      setCargando(true);
      setError(null);
    }
  };

  const elegir = (producto: Producto) => {
    onSelect(producto);
    setTexto(etiquetaProducto(producto));
    setConsulta("");
    seq.current += 1;
    setResultados([]);
    setAbierta(false);
    setActivo(-1);
    setCargando(false);
    setError(null);
  };

  const handleKeyDown = (e: ReactKeyboardEvent<HTMLInputElement>) => {
    if (e.key === "ArrowDown") {
      e.preventDefault();
      setAbierta(true);
      setActivo((a) => (resultados.length ? Math.min(a + 1, resultados.length - 1) : -1));
    } else if (e.key === "ArrowUp") {
      e.preventDefault();
      setActivo((a) => (resultados.length ? Math.max(a - 1, 0) : -1));
    } else if (e.key === "Enter" && abierta && activo >= 0 && resultados[activo]) {
      e.preventDefault();
      elegir(resultados[activo]);
    } else if (e.key === "Escape") {
      setAbierta(false);
      setActivo(-1);
    }
  };

  return (
    <div className="relative">
      <input
        id={id}
        type="text"
        role="combobox"
        aria-expanded={abierta}
        aria-controls={listaId}
        aria-autocomplete="list"
        aria-activedescendant={abierta && activo >= 0 ? `${id}-opcion-${activo}` : undefined}
        autoComplete="off"
        value={texto}
        placeholder="Nombre o código (mín. 2 caracteres)"
        onChange={(e) => handleChange(e.target.value)}
        onFocus={() => {
          if (texto.trim().length >= 2) setAbierta(true);
        }}
        onBlur={() => setAbierta(false)}
        onKeyDown={handleKeyDown}
        className="w-full px-2 py-1.5 border border-gray-300 rounded-md text-sm text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
      />
      {abierta && (
        <ul
          id={listaId}
          role="listbox"
          aria-label="Productos coincidentes"
          className="absolute z-20 mt-1 w-full max-h-56 overflow-y-auto border border-gray-200 rounded-md bg-white shadow-lg"
        >
          {cargando && (
            <li className="px-2 py-1.5 text-xs text-gray-500" role="presentation">
              Buscando productos...
            </li>
          )}
          {!cargando && error && (
            <li className="px-2 py-1.5 text-xs text-red-600" role="presentation">{error}</li>
          )}
          {!cargando && !error && resultados.length === 0 && texto.trim().length >= 2 && (
            <li className="px-2 py-1.5 text-xs text-gray-500" role="presentation">
              Sin coincidencias
            </li>
          )}
          {resultados.map((p, i) => (
            <li
              key={p.id}
              id={`${id}-opcion-${i}`}
              role="option"
              aria-selected={value?.id === p.id}
              className={`px-2 py-1.5 text-sm cursor-pointer ${
                i === activo ? "bg-blue-50 text-blue-800" : "text-gray-900 hover:bg-gray-50"
              }`}
              onMouseDown={(e) => e.preventDefault()}
              onClick={() => elegir(p)}
            >
              {etiquetaProducto(p)} — {fmtMoney(p.precioVenta)} — stock: {p.stockActual}
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}

export default function VentasPage() {
  const { tienePermiso } = useAuth();
  const [ventas, setVentas] = useState<Venta[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [info, setInfo] = useState<string | null>(null);

  // Alta de venta (RF-040)
  const [showForm, setShowForm] = useState(false);
  const [form, setForm] = useState<VentaFormData>(emptyForm);
  const [saving, setSaving] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);

  // Detalle de una venta (RF-049)
  const [detalle, setDetalle] = useState<Venta | null>(null);

  // Búsqueda (client-side): se aplica sobre la lista ya cargada, sin cambiar
  // el orden (fecha descendente) ni volver a pedir datos al servidor.
  const [filtros, setFiltros] = useState<FiltrosVentas>(emptyFiltros);
  const [filtrosAplicados, setFiltrosAplicados] = useState<FiltrosVentas>(emptyFiltros);

  const loadVentas = useCallback(async () => {
    try {
      const data = await api.get<Venta[]>("/api/Ventas");
      setVentas(data);
      setError(null);
    } catch (err) {
      setError(err instanceof Error ? err.message : "Error al cargar las ventas");
    } finally {
      setLoading(false);
    }
  }, []);

  // Productos elegidos en las líneas (con precio y stock), sin duplicados.
  const productos = useMemo(() => {
    const porId = new Map<number, Producto>();
    for (const d of form.detalles) if (d.producto) porId.set(d.producto.id, d.producto);
    return Array.from(porId.values());
  }, [form.detalles]);

  // Carga inicial (RF-048). Fetch encadenado en el efecto: no invocar setState
  // de forma directa dentro del mismo (react-hooks/set-state-in-effect).
  useEffect(() => {
    api
      .get<Venta[]>("/api/Ventas")
      .then(setVentas)
      .catch((err) =>
        setError(err instanceof Error ? err.message : "Error al cargar las ventas")
      )
      .finally(() => setLoading(false));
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

  // Guarda el producto elegido en su línea (id, precio y stock).
  const handleProductoSelect = (index: number, producto: Producto) => {
    updateDetalle(index, { productoId: String(producto.id), producto });
  };

  const handleSearch = () =>
    setFiltrosAplicados({
      numero: filtros.numero.trim(),
      vendedor: filtros.vendedor.trim(),
      pago: filtros.pago.trim(),
      estado: filtros.estado,
    });

  const handleClearFilters = () => {
    setFiltros(emptyFiltros);
    setFiltrosAplicados(emptyFiltros);
  };

  // Case-insensitive sobre lo que ya está en memoria.
  const ventasFiltradas = ventas.filter((v) => {
    const f = filtrosAplicados;
    if (f.numero && !String(v.id).includes(f.numero)) return false;
    if (
      f.vendedor &&
      !v.usuarioNombre.toLocaleLowerCase().includes(f.vendedor.toLocaleLowerCase())
    )
      return false;
    if (f.pago && !v.metodoPago.toLocaleLowerCase().includes(f.pago.toLocaleLowerCase()))
      return false;
    // Estado (combinable con los demás filtros): "vigentes" = no anuladas.
    if (f.estado === "vigentes" && v.anulada) return false;
    if (f.estado === "anuladas" && !v.anulada) return false;
    return true;
  });

  // Orden de presentación: las activas primero y las anuladas después de
  // todas ellas, conservando dentro de cada grupo el orden actual (partición
  // estable de la lista ya filtrada; no toca estados, fechas ni registros).
  const ventasOrdenadas = [
    ...ventasFiltradas.filter((v) => !v.anulada),
    ...ventasFiltradas.filter((v) => v.anulada),
  ];

  // Total estimado en pantalla (referencia): el backend calcula el definitivo
  // con el precio vigente (RF-042, RF-043).
  const totalEstimado = form.detalles.reduce((sum, d) => {
    const producto = productos.find((p) => String(p.id) === d.productoId);
    const cantidad = Number(d.cantidad);
    if (!producto || !Number.isFinite(cantidad)) return sum;
    return sum + producto.precioVenta * cantidad;
  }, 0);

  // Disponibilidad para una línea: el stock del producto menos lo que ya se
  // pidió en las OTRAS líneas del mismo producto (el mismo producto puede
  // repetirse). El backend valida exactamente lo mismo y es lo definitivo.
  const disponibleEnLinea = (index: number): number | undefined => {
    const d = form.detalles[index];
    const producto = productos.find((p) => String(p.id) === d.productoId);
    if (!producto) return undefined;
    const enOtrasLineas = form.detalles.reduce(
      (sum, x, i) =>
        i !== index && x.productoId === d.productoId
          ? sum + (Number(x.cantidad) || 0)
          : sum,
      0
    );
    return Math.max(producto.stockActual - enOtrasLineas, 0);
  };

  const handleSubmit = async () => {
    setFormError(null);

    if (!form.metodoPago) return setFormError("El método de pago es requerido.");
    if (form.detalles.length === 0)
      return setFormError("La venta debe tener al menos un producto.");

    const detalles: { productoId: number; cantidad: number }[] = [];
    const requeridoPorProducto = new Map<number, { producto: Producto; cantidad: number }>();
    for (const [i, d] of form.detalles.entries()) {
      if (!d.productoId) return setFormError(`Detalle ${i + 1}: seleccione un producto.`);
      const cantidad = Number(d.cantidad);
      if (!Number.isInteger(cantidad) || cantidad <= 0)
        return setFormError(`Detalle ${i + 1}: la cantidad debe ser un entero mayor a cero.`);

      const producto = productos.find((p) => String(p.id) === d.productoId);
      if (producto) {
        const previo = requeridoPorProducto.get(producto.id);
        requeridoPorProducto.set(producto.id, {
          producto,
          cantidad: (previo?.cantidad ?? 0) + cantidad,
        });
      }
      detalles.push({ productoId: Number(d.productoId), cantidad });
    }

    // RF-047 / RF-025: la cantidad TOTAL por producto no puede superar el
    // stock disponible (misma regla que aplica el backend, que es la
    // validación definitiva). Se suma porque el producto puede repetirse.
    for (const { producto, cantidad } of requeridoPorProducto.values()) {
      if (cantidad > producto.stockActual)
        return setFormError(
          `Stock insuficiente para '${producto.nombre}': se solicitan ${cantidad} ` +
            `y hay ${producto.stockActual} disponibles.`
        );
    }

    setSaving(true);
    try {
      const venta = await api.post<Venta>("/api/Ventas", {
        metodoPago: form.metodoPago,
        detalles,
      });
      setInfo(`Venta #${venta.id} registrada por ${fmtMoney(venta.total)}. Stock actualizado.`);
      closeForm();
      await loadVentas();
      // Sin descarga del catálogo: la próxima búsqueda trae datos frescos.
      setTimeout(() => setInfo(null), 4000);
    } catch (err) {
      setFormError(err instanceof Error ? err.message : "Error al registrar la venta");
    } finally {
      setSaving(false);
    }
  };

  // Anulación (RF-050): conserva la información y restituye el stock.
  const handleAnular = async (venta: Venta) => {
    if (!confirm(`¿Anular la venta #${venta.id} por ${fmtMoney(venta.total)}?\n\nSe restituirá el stock y, si la caja donde se registró ya se cerró, el egreso compensador se hará en la caja abierta actual. Si no hay caja abierta, no se anulará nada.`)) {
      return;
    }
    setError(null);
    try {
      await api.delete(`/api/Ventas/${venta.id}`);
      setInfo(`Venta #${venta.id} anulada. Stock restituido.`);
      if (detalle?.id === venta.id) setDetalle(null);
      await loadVentas();
      setTimeout(() => setInfo(null), 4000);
    } catch (err) {
      setError(err instanceof Error ? err.message : "Error al anular la venta");
    }
  };

  // Reactivación: sólo cambia el estado de la venta (mismo permiso que la
  // anulación). No modifica stock, caja, importes ni detalles.
  const handleReactivar = async (venta: Venta) => {
    if (
      !confirm(
        `¿Reactivar la venta #${venta.id} por ${fmtMoney(venta.total)}?\n\n` +
          "La venta volverá a figurar como activa. No se modificarán stock, " +
          "caja ni importes."
      )
    ) {
      return;
    }
    setError(null);
    try {
      await api.put(`/api/Ventas/${venta.id}/reactivar`, {});
      setInfo(`Venta #${venta.id} reactivada.`);
      if (detalle?.id === venta.id) setDetalle(null);
      await loadVentas();
      setTimeout(() => setInfo(null), 4000);
    } catch (err) {
      setError(err instanceof Error ? err.message : "Error al reactivar la venta");
    }
  };

  const verDetalle = async (id: number) => {
    setError(null);
    try {
      const data = await api.get<Venta>(`/api/Ventas/${id}`);
      setDetalle(data);
    } catch (err) {
      setError(err instanceof Error ? err.message : "Error al cargar el detalle");
    }
  };

  return (
    <div>
      <div className="flex items-center justify-between mb-4">
        <h1 className="text-2xl font-bold text-black">Ventas</h1>
        {tienePermiso("ventas.crear") && (
          <button
            onClick={openCreate}
            className="bg-blue-600 text-white px-4 py-2 rounded-md hover:bg-blue-700 transition-colors text-sm"
          >
            Nueva venta
          </button>
        )}
      </div>

      {loading && <p className="text-gray-600">Cargando ventas...</p>}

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

      {/* Formulario de alta (RF-040 a RF-047) */}
      {showForm && (
        <div className="mb-6 bg-white border border-gray-200 rounded-lg p-4">
          <h2 className="text-lg font-semibold text-gray-800 mb-3">Nueva venta</h2>

          {formError && (
            <p className="text-red-600 bg-red-50 border border-red-200 rounded-md p-3 mb-3 text-sm">
              {formError}
            </p>
          )}

          <div className="grid grid-cols-1 md:grid-cols-2 gap-3 mb-4">
            <div>
              <label htmlFor="v-metodo" className="block text-sm font-medium text-gray-700 mb-1">
                Método de pago *
              </label>
              <select
                id="v-metodo"
                value={form.metodoPago}
                onChange={(e) => setForm({ ...form, metodoPago: e.target.value })}
                className="w-full px-3 py-2 border border-gray-300 rounded-md text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
              >
                {METODOS_PAGO.map((m) => (
                  <option key={m} value={m}>
                    {m}
                  </option>
                ))}
              </select>
            </div>
          </div>

          <p className="text-sm font-medium text-gray-700 mb-2">Productos vendidos *</p>
          <div className="space-y-2 mb-3">
            {form.detalles.map((d, i) => {
              const producto = productos.find((p) => String(p.id) === d.productoId);
              const cantidad = Number(d.cantidad);
              const subtotal = producto && Number.isFinite(cantidad) ? producto.precioVenta * cantidad : 0;
              return (
                <div key={i} className="flex flex-wrap items-end gap-2 border border-gray-200 rounded-md p-2">
                  <div className="flex-1 min-w-48">
                    <label htmlFor={`v-prod-${i}`} className="block text-xs text-gray-600 mb-1">
                      Producto
                    </label>
                    <ComboboxProducto
                      id={`v-prod-${i}`}
                      value={d.producto ?? null}
                      onSelect={(producto) => handleProductoSelect(i, producto)}
                    />
                  </div>
                  <div className="w-24">
                    <label htmlFor={`v-cant-${i}`} className="block text-xs text-gray-600 mb-1">
                      Cantidad
                    </label>
                    <input
                      id={`v-cant-${i}`}
                      type="number"
                      min={1}
                      max={disponibleEnLinea(i)}
                      step={1}
                      value={d.cantidad}
                      onChange={(e) => updateDetalle(i, { cantidad: e.target.value })}
                      className="w-full px-2 py-1.5 border border-gray-300 rounded-md text-sm text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
                    />
                  </div>
                  <div className="w-28 text-sm text-gray-700 pb-1.5">
                    <span className="block text-xs text-gray-600">Subtotal (ref.)</span>
                    {fmtMoney(subtotal)}
                  </div>
                  <button
                    onClick={() => removeDetalle(i)}
                    disabled={form.detalles.length === 1}
                    className="px-2 py-1.5 text-sm text-red-600 hover:text-red-800 disabled:opacity-40"
                    title="Quitar producto de la venta"
                  >
                    Quitar
                  </button>
                </div>
              );
            })}
          </div>

          <div className="flex items-center gap-3 mb-4">
            <button
              onClick={addDetalle}
              className="bg-gray-200 text-gray-700 px-3 py-1.5 rounded-md hover:bg-gray-300 transition-colors text-sm"
            >
              + Agregar producto
            </button>
            <span className="text-sm text-gray-700">
              Total estimado: <strong>{fmtMoney(totalEstimado)}</strong>
              <span className="text-gray-400 text-xs"> (el definitivo lo calcula el backend)</span>
            </span>
          </div>

          <div className="flex gap-2">
            <button
              onClick={handleSubmit}
              disabled={saving}
              className="bg-blue-600 text-white px-4 py-2 rounded-md hover:bg-blue-700 transition-colors text-sm disabled:opacity-50 disabled:cursor-not-allowed"
            >
              {saving ? "Registrando..." : "Registrar venta"}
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

      {/* Detalle de una venta (RF-049) */}
      {detalle && (
        <div className="mb-6 bg-white border border-gray-200 rounded-lg p-4">
          <div className="flex items-center justify-between mb-3">
            <h2 className="text-lg font-semibold text-gray-800">
              Venta #{detalle.id} — {fmtMoney(detalle.total)}
            </h2>
            <button
              onClick={() => setDetalle(null)}
              className="text-sm text-gray-600 hover:text-gray-800"
            >
              Cerrar
            </button>
          </div>
          <p className="text-sm text-gray-600 mb-3">
            {fmtFecha(detalle.fecha)} · Vendedor: {detalle.usuarioNombre} · {detalle.metodoPago}
            {detalle.anulada ? " · ANULADA" : ""}
          </p>
          <div className="overflow-x-auto rounded-lg border border-gray-200">
            <table className="min-w-full divide-y divide-gray-200">
              <thead className="bg-gray-50">
                <tr>
                  <th className="px-3 py-2 text-left text-sm font-semibold text-gray-700">Producto</th>
                  <th className="px-3 py-2 text-right text-sm font-semibold text-gray-700">Cantidad</th>
                  <th className="px-3 py-2 text-right text-sm font-semibold text-gray-700">Precio unitario</th>
                  <th className="px-3 py-2 text-right text-sm font-semibold text-gray-700">Subtotal</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-gray-100">
                {detalle.detalles.map((d, i) => (
                  <tr key={d.id ?? i}>
                    <td className="px-3 py-2 text-sm text-gray-900">{d.productoNombre}</td>
                    <td className="px-3 py-2 text-sm text-gray-900 text-right">{d.cantidad}</td>
                    <td className="px-3 py-2 text-sm text-gray-600 text-right">{fmtMoney(d.precioUnitario)}</td>
                    <td className="px-3 py-2 text-sm text-gray-900 text-right">{fmtMoney(d.subtotal)}</td>
                  </tr>
                ))}
              </tbody>
              <tfoot>
                <tr className="bg-gray-50">
                  <td colSpan={3} className="px-3 py-2 text-sm font-semibold text-gray-700 text-right">
                    Total
                  </td>
                  <td className="px-3 py-2 text-sm font-bold text-gray-900 text-right">
                    {fmtMoney(detalle.total)}
                  </td>
                </tr>
              </tfoot>
            </table>
          </div>
        </div>
      )}

      {/* Búsqueda por número, vendedor, pago y estado (client-side) */}
      <div className="mb-6 bg-white border border-gray-200 rounded-lg p-4">
        <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
          <div>
            <label htmlFor="f-venta-numero" className="block text-xs font-medium text-gray-600 mb-1">
              Número de venta
            </label>
            <input
              id="f-venta-numero"
              type="text"
              value={filtros.numero}
              onChange={(e) => setFiltros({ ...filtros, numero: e.target.value })}
              onKeyDown={(e) => e.key === "Enter" && handleSearch()}
              className="w-full px-2 py-1.5 border border-gray-300 rounded-md text-sm text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
              placeholder="Ej: 12"
            />
          </div>
          <div>
            <label htmlFor="f-venta-vendedor" className="block text-xs font-medium text-gray-600 mb-1">
              Vendedor
            </label>
            <input
              id="f-venta-vendedor"
              type="text"
              value={filtros.vendedor}
              onChange={(e) => setFiltros({ ...filtros, vendedor: e.target.value })}
              onKeyDown={(e) => e.key === "Enter" && handleSearch()}
              className="w-full px-2 py-1.5 border border-gray-300 rounded-md text-sm text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
              placeholder="Buscar por vendedor"
            />
          </div>
          <div>
            <label htmlFor="f-venta-pago" className="block text-xs font-medium text-gray-600 mb-1">
              Método de pago
            </label>
            <select
              id="f-venta-pago"
              value={filtros.pago}
              onChange={(e) => setFiltros({ ...filtros, pago: e.target.value })}
              className="w-full px-2 py-1.5 border border-gray-300 rounded-md text-sm text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
            >
              <option value="">Todos</option>
              {METODOS_PAGO.map((m) => (
                <option key={m} value={m}>
                  {m}
                </option>
              ))}
            </select>
          </div>
          <div>
            <label htmlFor="f-venta-estado" className="block text-xs font-medium text-gray-600 mb-1">
              Estado
            </label>
            <select
              id="f-venta-estado"
              value={filtros.estado}
              onChange={(e) => setFiltros({ ...filtros, estado: e.target.value })}
              className="w-full px-2 py-1.5 border border-gray-300 rounded-md text-sm text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
            >
              <option value="">Todas</option>
              <option value="vigentes">Vigentes</option>
              <option value="anuladas">Anuladas</option>
            </select>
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

      {!loading && !error && ventas.length === 0 && (
        <p className="text-gray-600">No hay ventas registradas.</p>
      )}

      {!loading && ventas.length > 0 && ventasFiltradas.length === 0 && (
        <p className="text-gray-600">No hay resultados para la búsqueda.</p>
      )}

      {!loading && ventasFiltradas.length > 0 && (
        <div className="overflow-x-auto rounded-lg border border-gray-200 bg-white">
          <table className="min-w-full divide-y divide-gray-200">
            <thead className="bg-gray-50">
              <tr>
                <th className="px-3 py-3 text-left text-sm font-semibold text-gray-700">#</th>
                <th className="px-3 py-3 text-left text-sm font-semibold text-gray-700">Fecha</th>
                <th className="px-3 py-3 text-left text-sm font-semibold text-gray-700">Vendedor</th>
                <th className="px-3 py-3 text-left text-sm font-semibold text-gray-700">Pago</th>
                <th className="px-3 py-3 text-right text-sm font-semibold text-gray-700">Total</th>
                <th className="px-3 py-3 text-center text-sm font-semibold text-gray-700">Estado</th>
                <th className="px-3 py-3 text-right text-sm font-semibold text-gray-700">Acciones</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-gray-100">
              {ventasOrdenadas.map((v) => (
                <tr key={v.id} className="hover:bg-gray-50">
                  <td className="px-3 py-2 text-sm text-gray-900 font-mono">{v.id}</td>
                  <td className="px-3 py-2 text-sm text-gray-900">{fmtFecha(v.fecha)}</td>
                  <td className="px-3 py-2 text-sm text-gray-600">{v.usuarioNombre}</td>
                  <td className="px-3 py-2 text-sm text-gray-600">{v.metodoPago}</td>
                  <td className="px-3 py-2 text-sm text-gray-900 text-right">{fmtMoney(v.total)}</td>
                  <td className="px-3 py-2 text-center text-sm">
                    <span
                      className={`inline-block rounded-full px-2 py-0.5 text-xs font-medium ${
                        v.anulada
                          ? "bg-gray-100 text-gray-500"
                          : "bg-green-100 text-green-700"
                      }`}
                    >
                      {v.anulada ? "Anulada" : "Activa"}
                    </span>
                  </td>
                  <td className="px-3 py-2 text-sm text-right whitespace-nowrap">
                    <button
                      onClick={() => verDetalle(v.id)}
                      className="text-blue-600 hover:text-blue-800 mr-3"
                    >
                      Detalle
                    </button>
                    {!v.anulada && tienePermiso("ventas.anular") && (
                      <button
                        onClick={() => handleAnular(v)}
                        className="text-red-600 hover:text-red-800"
                        title="Anular venta"
                      >
                        Anular
                      </button>
                    )}
                    {v.anulada && tienePermiso("ventas.anular") && (
                      <button
                        onClick={() => handleReactivar(v)}
                        className="text-blue-600 hover:text-blue-800"
                        title="Reactivar venta"
                      >
                        Reactivar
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
