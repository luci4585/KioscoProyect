"use client";

import { useCallback, useEffect, useRef, useState } from "react";
import { useAuth } from "@/lib/AuthProvider";
import { fmtFecha } from "@/lib/fechas";
import { api } from "@/services/api";
import { MovimientoStock, Stock } from "@/types";

interface MovimientoForm {
  productoId: number;
  productoNombre: string;
  tipo: "ingreso" | "egreso";
  cantidad: string;
}

interface FiltrosStock {
  producto: string;
  codigo: string;
  cantidad: string;
  minimo: string;
}

const emptyFiltros: FiltrosStock = { producto: "", codigo: "", cantidad: "", minimo: "" };

/** Etiquetas legibles de las operaciones de origen del historial. */
const ORIGENES_STOCK: Record<string, string> = {
  Apertura: "Apertura de inventario",
  Compra: "Compra",
  Venta: "Venta",
  AnulacionCompra: "Anulación de compra",
  AnulacionVenta: "Anulación de venta",
  Ajuste: "Ajuste manual",
};

export default function StockPage() {
  const { tienePermiso } = useAuth();
  // Escrituras de stock: permiso granular (misma regla que el backend).
  const puedeGestionar = tienePermiso("stock.gestionar");
  const [stocks, setStocks] = useState<Stock[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [info, setInfo] = useState<string | null>(null);

  // Búsqueda (client-side): se aplica sobre la vista cargada (todos/alertas)
  // sin cambiar el orden original ni los datos del servidor.
  const [filtros, setFiltros] = useState<FiltrosStock>(emptyFiltros);
  const [filtrosAplicados, setFiltrosAplicados] = useState<FiltrosStock>(emptyFiltros);

  // Vista: "todos" (RF-021) o "alertas" (RF-026)
  const [vista, setVista] = useState<"todos" | "alertas">("todos");

  // Movimientos manuales: ingreso (RF-022) / egreso (RF-023)
  const [movimiento, setMovimiento] = useState<MovimientoForm | null>(null);
  const [saving, setSaving] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);

  // Mismo mecanismo de desplazamiento que el módulo Productos (Editar):
  // referencia al contenedor del formulario + scrollIntoView suave.
  const formRef = useRef<HTMLDivElement>(null);
  // Historial: mismo patrón de referencia + scroll suave, ahora sobre la
  // sección superior de la pantalla (antes se abría en ventana superpuesta).
  const historialRef = useRef<HTMLDivElement>(null);

  // Historial de movimientos de stock (consulta abierta a todos los roles).
  const [historial, setHistorial] = useState<{
    producto: Stock;
    movimientos: MovimientoStock[];
    cargando: boolean;
    error: string | null;
  } | null>(null);

  const verHistorial = async (s: Stock) => {
    setHistorial({ producto: s, movimientos: [], cargando: true, error: null });
    // La sección ya está arriba de todo: se desplaza hasta ella apenas se abre
    // (mismo patrón que desplazarAlFormulario, sin modificar ese mecanismo).
    requestAnimationFrame(() => {
      historialRef.current?.scrollIntoView({ behavior: "smooth", block: "start" });
    });
    try {
      const data = await api.get<MovimientoStock[]>(
        `/api/Stock/producto/${s.id}/movimientos`
      );
      setHistorial({ producto: s, movimientos: data, cargando: false, error: null });
    } catch (err) {
      setHistorial({
        producto: s,
        movimientos: [],
        cargando: false,
        error: err instanceof Error ? err.message : "Error al cargar el historial",
      });
    }
  };

  const loadStock = useCallback(async (v: "todos" | "alertas") => {
    try {
      const endpoint = v === "alertas" ? "/api/Stock/alertas" : "/api/Stock";
      const data = await api.get<Stock[]>(endpoint);
      setStocks(data);
      setError(null);
    } catch (err) {
      setError(err instanceof Error ? err.message : "Error al cargar el stock");
    } finally {
      setLoading(false);
    }
  }, []);

  // Carga inicial (RF-021). Fetch encadenado en el efecto: no invocar
  // setState de forma directa dentro del mismo (react-hooks/set-state-in-effect).
  useEffect(() => {
    api
      .get<Stock[]>("/api/Stock")
      .then(setStocks)
      .catch((err) =>
        setError(err instanceof Error ? err.message : "Error al cargar el stock")
      )
      .finally(() => setLoading(false));
  }, []);

  const cambiarVista = async (v: "todos" | "alertas") => {
    setVista(v);
    setLoading(true);
    await loadStock(v);
  };

  const handleSearch = () =>
    setFiltrosAplicados({
      producto: filtros.producto.trim(),
      codigo: filtros.codigo.trim(),
      cantidad: filtros.cantidad.trim(),
      minimo: filtros.minimo.trim(),
    });

  const handleClearFilters = () => {
    setFiltros(emptyFiltros);
    setFiltrosAplicados(emptyFiltros);
  };

  // Case-insensitive sobre lo ya cargado: el filtro no vuelve a pedir datos
  // y conserva el orden que trae el backend.
  const stocksFiltrados = stocks.filter((s) => {
    if (
      filtrosAplicados.producto &&
      !s.productoNombre.toLocaleLowerCase().includes(filtrosAplicados.producto.toLocaleLowerCase())
    )
      return false;
    if (
      filtrosAplicados.codigo &&
      !s.productoCodigo.toLocaleLowerCase().includes(filtrosAplicados.codigo.toLocaleLowerCase())
    )
      return false;
    // Cantidad / Mínimo: campos numéricos → coincidencia numérica exacta
    // (mismo mecanismo client-side, sólo cambia la comparación).
    if (
      filtrosAplicados.cantidad &&
      s.cantidad !== Number(filtrosAplicados.cantidad)
    )
      return false;
    if (
      filtrosAplicados.minimo &&
      s.stockMinimo !== Number(filtrosAplicados.minimo)
    )
      return false;
    return true;
  });

  const desplazarAlFormulario = () => {
    requestAnimationFrame(() => {
      formRef.current?.scrollIntoView({ behavior: "smooth", block: "start" });
    });
  };

  const openMovimiento = (stock: Stock, tipo: "ingreso" | "egreso") => {
    setMovimiento({
      productoId: stock.productoId,
      productoNombre: stock.productoNombre,
      tipo,
      cantidad: "",
    });
    setFormError(null);
    desplazarAlFormulario();
  };

  const closeMovimiento = () => {
    setMovimiento(null);
    setFormError(null);
  };

  const handleSubmit = async () => {
    if (saving) return; // Enter no debe duplicar el movimiento de stock
    setFormError(null);
    if (!movimiento) return;

    const cantidad = Number(movimiento.cantidad);
    if (!Number.isInteger(cantidad) || cantidad <= 0) {
      setFormError("La cantidad debe ser un número entero mayor a cero.");
      return;
    }

    setSaving(true);
    try {
      await api.post(`/api/Stock/${movimiento.tipo}`, {
        productoId: movimiento.productoId,
        cantidad,
      });
      setInfo(
        movimiento.tipo === "ingreso"
          ? `Ingreso de ${cantidad} unidades registrado.`
          : `Egreso de ${cantidad} unidades registrado.`
      );
      closeMovimiento();
      await loadStock(vista);
      setTimeout(() => setInfo(null), 3000);
    } catch (err) {
      setFormError(err instanceof Error ? err.message : "Error al registrar el movimiento");
    } finally {
      setSaving(false);
    }
  };

  const fmtCantidad = (s: Stock) => (
    <span
      className={s.stockBajo ? "text-red-600 font-medium" : "text-gray-900"}
      title={s.stockBajo ? "Stock igual o inferior al mínimo" : undefined}
    >
      {s.cantidad}
    </span>
  );

  return (
    <div>
      <div className="flex items-center justify-between mb-4">
        <h1 className="text-2xl font-bold text-black">Stock</h1>
        <div className="flex gap-2">
          <button
            onClick={() => cambiarVista("todos")}
            className={`px-4 py-2 rounded-md text-sm transition-colors ${
              vista === "todos"
                ? "bg-blue-600 text-white"
                : "bg-gray-200 text-gray-700 hover:bg-gray-300"
            }`}
          >
            Todos
          </button>
          <button
            onClick={() => cambiarVista("alertas")}
            className={`px-4 py-2 rounded-md text-sm transition-colors ${
              vista === "alertas"
                ? "bg-red-600 text-white"
                : "bg-gray-200 text-gray-700 hover:bg-gray-300"
            }`}
          >
            Alertas de stock bajo
          </button>
        </div>
      </div>

      {/* Historial de movimientos: sección arriba de todo de la pantalla
          (reemplaza la ventana superpuesta; mismos datos y estados) */}
      {historial && (
        <div
          ref={historialRef}
          className="mb-6 bg-white border border-gray-200 rounded-lg p-4"
        >
          <div className="flex items-center justify-between mb-3">
            <h2 className="text-lg font-semibold text-gray-800">
              Historial de {historial.producto.productoNombre} (
              <span className="font-mono text-sm">{historial.producto.productoCodigo}</span>)
            </h2>
            <button
              onClick={() => setHistorial(null)}
              className="text-gray-500 hover:text-gray-700 text-lg"
              aria-label="Cerrar historial"
            >
              ✕
            </button>
          </div>
          {historial.cargando && (
            <p className="text-gray-600">Cargando historial...</p>
          )}
          {historial.error && (
            <p className="text-red-600 bg-red-50 border border-red-200 rounded-md p-3 mb-3">
              {historial.error}
            </p>
          )}
          {!historial.cargando &&
            !historial.error &&
            historial.movimientos.length === 0 && (
              <p className="text-gray-600">
                Todavía no hay movimientos registrados para este producto.
              </p>
            )}
          {historial.movimientos.length > 0 && (
            <table className="min-w-full divide-y divide-gray-200">
              <thead className="bg-gray-50">
                <tr>
                  <th className="px-3 py-2 text-left text-sm font-semibold text-gray-700">
                    Fecha
                  </th>
                  <th className="px-3 py-2 text-left text-sm font-semibold text-gray-700">
                    Tipo
                  </th>
                  <th className="px-3 py-2 text-right text-sm font-semibold text-gray-700">
                    Cantidad
                  </th>
                  <th className="px-3 py-2 text-left text-sm font-semibold text-gray-700">
                    Origen
                  </th>
                  <th className="px-3 py-2 text-left text-sm font-semibold text-gray-700">
                    Responsable
                  </th>
                </tr>
              </thead>
              <tbody className="divide-y divide-gray-100">
                {historial.movimientos.map((m) => (
                  <tr key={m.id} className="hover:bg-gray-50">
                    <td className="px-3 py-2 text-sm text-gray-600">
                      {fmtFecha(m.fecha)}
                    </td>
                    <td className="px-3 py-2 text-sm">
                      <span
                        className={`inline-block rounded-full px-2 py-0.5 text-xs font-medium ${
                          m.tipoMovimiento === "Ingreso"
                            ? "bg-green-100 text-green-700"
                            : "bg-red-100 text-red-700"
                        }`}
                      >
                        {m.tipoMovimiento === "Ingreso" ? "Ingreso" : "Egreso"}
                      </span>
                    </td>
                    <td className="px-3 py-2 text-sm text-right font-medium text-gray-900">
                      {m.tipoMovimiento === "Ingreso" ? "+" : "−"}
                      {m.cantidad}
                    </td>
                    <td className="px-3 py-2 text-sm text-gray-600">
                      {ORIGENES_STOCK[m.origen] ?? m.origen}
                      {m.origenId != null && (
                        <span className="text-gray-400"> #{m.origenId}</span>
                      )}
                    </td>
                    <td className="px-3 py-2 text-sm text-gray-600">
                      {m.usuarioNombre || "—"}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </div>
      )}

      {loading && <p className="text-gray-600">Cargando stock...</p>}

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

      {/* Búsqueda por producto, código, cantidad y mínimo (client-side, se
          aplica sobre la vista cargada: Todos o Alertas) */}
      <div className="mb-6 bg-white border border-gray-200 rounded-lg p-4">
        <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
          <div>
            <label htmlFor="f-stock-producto" className="block text-xs font-medium text-gray-600 mb-1">
              Producto
            </label>
            <input
              id="f-stock-producto"
              type="text"
              value={filtros.producto}
              onChange={(e) => setFiltros({ ...filtros, producto: e.target.value })}
              onKeyDown={(e) => e.key === "Enter" && handleSearch()}
              className="w-full px-2 py-1.5 border border-gray-300 rounded-md text-sm text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
              placeholder="Buscar por nombre de producto"
            />
          </div>
          <div>
            <label htmlFor="f-stock-codigo" className="block text-xs font-medium text-gray-600 mb-1">
              Código
            </label>
            <input
              id="f-stock-codigo"
              type="text"
              value={filtros.codigo}
              onChange={(e) => setFiltros({ ...filtros, codigo: e.target.value })}
              onKeyDown={(e) => e.key === "Enter" && handleSearch()}
              className="w-full px-2 py-1.5 border border-gray-300 rounded-md text-sm text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
              placeholder="Buscar por código"
            />
          </div>
          <div>
            <label htmlFor="f-stock-cantidad" className="block text-xs font-medium text-gray-600 mb-1">
              Cantidad
            </label>
            <input
              id="f-stock-cantidad"
              type="number"
              min={0}
              step={1}
              value={filtros.cantidad}
              onChange={(e) => setFiltros({ ...filtros, cantidad: e.target.value })}
              onKeyDown={(e) => e.key === "Enter" && handleSearch()}
              className="w-full px-2 py-1.5 border border-gray-300 rounded-md text-sm text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
              placeholder="Buscar por cantidad"
            />
          </div>
          <div>
            <label htmlFor="f-stock-minimo" className="block text-xs font-medium text-gray-600 mb-1">
              Mínimo
            </label>
            <input
              id="f-stock-minimo"
              type="number"
              min={0}
              step={1}
              value={filtros.minimo}
              onChange={(e) => setFiltros({ ...filtros, minimo: e.target.value })}
              onKeyDown={(e) => e.key === "Enter" && handleSearch()}
              className="w-full px-2 py-1.5 border border-gray-300 rounded-md text-sm text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
              placeholder="Buscar por mínimo"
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

      {/* Movimiento manual (RF-022 / RF-023) */}
      {movimiento && (
        <div ref={formRef} className="mb-6 bg-white border border-gray-200 rounded-lg p-4">
          <h2 className="text-lg font-semibold text-gray-800 mb-3">
            {movimiento.tipo === "ingreso" ? "Ingreso de stock" : "Egreso de stock"} —{" "}
            {movimiento.productoNombre}
          </h2>

          {formError && (
            <p className="text-red-600 bg-red-50 border border-red-200 rounded-md p-3 mb-3 text-sm">
              {formError}
            </p>
          )}

          <div className="flex flex-wrap items-end gap-3">
            <div>
              <label htmlFor="mov-cantidad" className="block text-sm font-medium text-gray-700 mb-1">
                Cantidad *
              </label>
              <input
                id="mov-cantidad"
                type="number"
                min={1}
                step={1}
                value={movimiento.cantidad}
                onChange={(e) => setMovimiento({ ...movimiento, cantidad: e.target.value })}
                onKeyDown={(e) => e.key === "Enter" && handleSubmit()}
                className="w-32 px-3 py-2 border border-gray-300 rounded-md text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
                placeholder="Ej: 10"
              />
            </div>
            <button
              onClick={handleSubmit}
              disabled={saving}
              className="bg-blue-600 text-white px-4 py-2 rounded-md hover:bg-blue-700 transition-colors text-sm disabled:opacity-50 disabled:cursor-not-allowed"
            >
              {saving ? "Registrando..." : "Confirmar"}
            </button>
            <button
              onClick={closeMovimiento}
              disabled={saving}
              className="bg-gray-200 text-gray-700 px-4 py-2 rounded-md hover:bg-gray-300 transition-colors text-sm"
            >
              Cancelar
            </button>
          </div>
        </div>
      )}

      {!loading && !error && stocks.length === 0 && vista === "todos" && (
        <p className="text-gray-600">No hay productos con stock registrado.</p>
      )}

      {!loading && stocks.length === 0 && vista === "alertas" && (
        <p className="text-green-700 bg-green-50 border border-green-200 rounded-md p-3">
          No hay productos con stock bajo. ✓
        </p>
      )}

      {!loading && stocks.length > 0 && stocksFiltrados.length === 0 && (
        <p className="text-gray-600">No hay resultados para la búsqueda.</p>
      )}

      {!loading && stocksFiltrados.length > 0 && (
        <div className="overflow-x-auto rounded-lg border border-gray-200 bg-white">
          <table className="min-w-full divide-y divide-gray-200">
            <thead className="bg-gray-50">
              <tr>
                <th className="px-3 py-3 text-left text-sm font-semibold text-gray-700">Producto</th>
                <th className="px-3 py-3 text-left text-sm font-semibold text-gray-700">Código</th>
                <th className="px-3 py-3 text-right text-sm font-semibold text-gray-700">Cantidad</th>
                <th className="px-3 py-3 text-right text-sm font-semibold text-gray-700">Mínimo</th>
                <th className="px-3 py-3 text-center text-sm font-semibold text-gray-700">Estado</th>
                <th className="px-3 py-3 text-center text-sm font-semibold text-gray-700">Historial</th>
                {puedeGestionar && (
                  <th className="px-3 py-3 text-right text-sm font-semibold text-gray-700">Acciones</th>
                )}
              </tr>
            </thead>
            <tbody className="divide-y divide-gray-100">
              {stocksFiltrados.map((s) => (
                <tr key={s.id} className="hover:bg-gray-50">
                  <td className="px-3 py-2 text-sm text-gray-900">{s.productoNombre}</td>
                  <td className="px-3 py-2 text-sm text-gray-600 font-mono">{s.productoCodigo}</td>
                  <td className="px-3 py-2 text-sm text-right">{fmtCantidad(s)}</td>
                  <td className="px-3 py-2 text-sm text-gray-600 text-right">{s.stockMinimo}</td>
                  <td className="px-3 py-2 text-center text-sm">
                    <span
                      className={`inline-block rounded-full px-2 py-0.5 text-xs font-medium ${
                        s.stockBajo
                          ? "bg-red-100 text-red-700"
                          : "bg-green-100 text-green-700"
                      }`}
                    >
                      {s.stockBajo ? "Stock bajo" : "OK"}
                    </span>
                  </td>
                  <td className="px-3 py-2 text-sm text-center">
                    <button
                      onClick={() => verHistorial(s)}
                      className="text-gray-600 hover:text-gray-900 underline"
                      title="Ver el historial de movimientos del producto"
                    >
                      Ver movimientos
                    </button>
                  </td>
                  {puedeGestionar && (
                    <td className="px-3 py-2 text-sm text-right whitespace-nowrap">
                      <button
                        onClick={() => openMovimiento(s, "ingreso")}
                        className="text-green-600 hover:text-green-800 mr-3"
                        title="Registrar ingreso"
                      >
                        Ingresar
                      </button>
                      <button
                        onClick={() => openMovimiento(s, "egreso")}
                        className="text-orange-600 hover:text-orange-800"
                        title="Registrar egreso"
                        disabled={s.cantidad === 0}
                      >
                        Egresar
                      </button>
                    </td>
                  )}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

    </div>
  );
}
