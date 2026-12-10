"use client";

import { useCallback, useEffect, useRef, useState } from "react";
import { api } from "@/services/api";
import { useAuth } from "@/lib/AuthProvider";
import { fmtFecha } from "@/lib/fechas";
import { parseNumero } from "@/lib/numero";
import { Caja, MovimientoCaja } from "@/types";

interface MovimientoForm {
  tipoMovimiento: string;
  monto: string;
  descripcion: string;
}

const emptyMovimiento: MovimientoForm = { tipoMovimiento: "Ingreso", monto: "", descripcion: "" };

const fmtMoney = (n: number) => `$${n.toLocaleString("es-AR", { minimumFractionDigits: 2 })}`;

interface FiltrosMovimientos {
  tipo: string;
  responsable: string;
}

interface FiltrosHistorial {
  numero: string;
  estado: string;
}

const emptyFiltrosMov: FiltrosMovimientos = { tipo: "", responsable: "" };
const emptyFiltrosHist: FiltrosHistorial = { numero: "", estado: "" };

export default function CajaPage() {
  const { tienePermiso } = useAuth();
  // Regla de cierre (backend idem): quien tiene caja.cerrar o caja.abrir
  // puede cerrar; movimientos admiten caja.movimientos o caja.abrir.
  const puedeCerrar = tienePermiso("caja.cerrar") || tienePermiso("caja.abrir");
  // Registro de ingresos/egresos (backend idem): caja.movimientos o
  // caja.abrir, con lo que el rol Empleado también puede registrarlos.
  const puedeRegistrar = tienePermiso("caja.movimientos") || tienePermiso("caja.abrir");
  const [cajaAbierta, setCajaAbierta] = useState<Caja | null>(null);
  const [historial, setHistorial] = useState<Caja[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [info, setInfo] = useState<string | null>(null);

  // Apertura (RF-051)
  const [montoApertura, setMontoApertura] = useState("");
  const [abriendo, setAbriendo] = useState(false);

  // Movimientos (RF-052)
  const [movimiento, setMovimiento] = useState<MovimientoForm>(emptyMovimiento);
  const [registrando, setRegistrando] = useState(false);

  // Cierre (RF-056 / RF-057)
  const [showCierre, setShowCierre] = useState(false);
  const [montoFinal, setMontoFinal] = useState("");
  const [cerrando, setCerrando] = useState(false);

  // Detalle del historial (RF-058)
  const [detalle, setDetalle] = useState<Caja | null>(null);
  // Mismo mecanismo de desplazamiento que Stock/Productos: referencia a la
  // sección de detalle + scrollIntoView suave apenas se abre.
  const detalleRef = useRef<HTMLDivElement>(null);

  const [formError, setFormError] = useState<string | null>(null);

  // Búsqueda (client-side): se aplica sobre los datos ya cargados, sin cambiar
  // el orden, los totales ni volver a pedir datos al servidor.
  const [filtrosMov, setFiltrosMov] = useState<FiltrosMovimientos>(emptyFiltrosMov);
  const [filtrosMovAplicados, setFiltrosMovAplicados] = useState<FiltrosMovimientos>(emptyFiltrosMov);
  const [filtrosHist, setFiltrosHist] = useState<FiltrosHistorial>(emptyFiltrosHist);
  const [filtrosHistAplicados, setFiltrosHistAplicados] = useState<FiltrosHistorial>(emptyFiltrosHist);

  const load = useCallback(async () => {
    try {
      const [abierta, cajas] = await Promise.all([
        api.get<Caja | null>("/api/Cajas/abierta"),
        api.get<Caja[]>("/api/Cajas"),
      ]);
      setCajaAbierta(abierta);
      setHistorial(cajas);
      setError(null);
    } catch (err) {
      setError(err instanceof Error ? err.message : "Error al cargar la caja");
    } finally {
      setLoading(false);
    }
  }, []);

  // Carga inicial (RF-055, RF-058). Fetch encadenado en el efecto: no invocar
  // setState de forma directa dentro del mismo (react-hooks/set-state-in-effect).
  useEffect(() => {
    Promise.all([
      api.get<Caja | null>("/api/Cajas/abierta"),
      api.get<Caja[]>("/api/Cajas"),
    ])
      .then(([abierta, cajas]) => {
        setCajaAbierta(abierta);
        setHistorial(cajas);
      })
      .catch((err) =>
        setError(err instanceof Error ? err.message : "Error al cargar la caja")
      )
      .finally(() => setLoading(false));
  }, []);

  const mostrarInfo = (msg: string) => {
    setInfo(msg);
    setTimeout(() => setInfo(null), 4000);
  };

  // RF-051: apertura con monto inicial.
  const handleAbrir = async () => {
    if (abriendo) return; // Enter no debe duplicar la apertura
    setFormError(null);
    const monto = parseNumero(montoApertura);
    if (Number.isNaN(monto) || monto <= 0) {
      setFormError("El monto inicial debe ser mayor a cero.");
      return;
    }
    setAbriendo(true);
    try {
      await api.post("/api/Cajas/abrir", { montoInicial: monto });
      mostrarInfo(`Caja abierta con monto inicial ${fmtMoney(monto)}.`);
      setMontoApertura("");
      await load();
    } catch (err) {
      setFormError(err instanceof Error ? err.message : "Error al abrir la caja");
    } finally {
      setAbriendo(false);
    }
  };

  // RF-052: registro de ingresos y egresos.
  const handleRegistrarMovimiento = async () => {
    setFormError(null);
    if (!cajaAbierta) return;
    const monto = parseNumero(movimiento.monto);
    if (Number.isNaN(monto) || monto <= 0) {
      setFormError("El monto debe ser mayor a cero.");
      return;
    }
    setRegistrando(true);
    try {
      await api.post(`/api/Cajas/${cajaAbierta.id}/movimientos`, {
        tipoMovimiento: movimiento.tipoMovimiento,
        monto,
        descripcion: movimiento.descripcion.trim() || null,
      });
      mostrarInfo(
        `${movimiento.tipoMovimiento} de ${fmtMoney(monto)} registrado en caja.`
      );
      setMovimiento(emptyMovimiento);
      await load();
    } catch (err) {
      setFormError(err instanceof Error ? err.message : "Error al registrar el movimiento");
    } finally {
      setRegistrando(false);
    }
  };

  // RF-056 / RF-057: cierre con monto informado y diferencia.
  const handleCerrar = async () => {
    if (cerrando) return; // el doble click no debe repetir el POST de cierre
    setFormError(null);
    if (!cajaAbierta) return;
    const monto = parseNumero(montoFinal);
    if (Number.isNaN(monto) || monto < 0) {
      setFormError("El monto final informado no puede ser negativo.");
      return;
    }
    // Cierre irreversible: se confirma con los importes a la vista.
    if (
      !confirm(
        `¿Cerrar la caja #${cajaAbierta.id}?\n\n` +
          `Saldo calculado: ${fmtMoney(cajaAbierta.saldoCalculado)}\n` +
          `Monto informado: ${fmtMoney(monto)}\n\n` +
          "Esta acción no se puede deshacer."
      )
    ) {
      return;
    }
    setCerrando(true);
    try {
      const caja = await api.post<Caja>(`/api/Cajas/${cajaAbierta.id}/cerrar`, {
        montoFinalInformado: monto,
      });
      const dif = caja.diferencia ?? 0;
      mostrarInfo(
        dif === 0
          ? `Caja cerrada sin diferencias (saldo ${fmtMoney(caja.saldoCalculado)}).`
          : `Caja cerrada con diferencia ${fmtMoney(dif)} (calculado ${fmtMoney(caja.saldoCalculado)}).`
      );
      setShowCierre(false);
      setMontoFinal("");
      setDetalle(null);
      await load();
    } catch (err) {
      setFormError(err instanceof Error ? err.message : "Error al cerrar la caja");
    } finally {
      setCerrando(false);
    }
  };

  // Al abrir el modal se refresca la caja: el "Saldo calculado" que se
  // confirma debe reflejar los movimientos ocurridos desde la carga inicial.
  const abrirCierre = async () => {
    setFormError(null);
    try {
      const data = await api.get<Caja | null>("/api/Cajas/abierta");
      if (data) {
        setCajaAbierta(data);
        setShowCierre(true);
      } else {
        await load(); // se cerró en otra pestaña: no hay nada que cerrar
      }
    } catch {
      // Sin refresh se conserva el valor en memoria (no se bloquea el cierre).
      setShowCierre(true);
    }
  };

  const verDetalle = async (id: number) => {
    setError(null);
    try {
      const data = await api.get<Caja>(`/api/Cajas/${id}`);
      setDetalle(data);
      // Detalle abierto: se desplaza hasta su sección (mismo patrón que
      // verHistorial; si falla la carga no hay sección y no se desplaza).
      requestAnimationFrame(() => {
        detalleRef.current?.scrollIntoView({ behavior: "smooth", block: "start" });
      });
    } catch (err) {
      setError(err instanceof Error ? err.message : "Error al cargar el detalle");
    }
  };

  const handleSearchMov = () =>
    setFiltrosMovAplicados({
      tipo: filtrosMov.tipo.trim(),
      responsable: filtrosMov.responsable.trim(),
    });

  const handleClearMov = () => {
    setFiltrosMov(emptyFiltrosMov);
    setFiltrosMovAplicados(emptyFiltrosMov);
  };

  const handleSearchHist = () =>
    setFiltrosHistAplicados({
      numero: filtrosHist.numero.trim(),
      estado: filtrosHist.estado.trim(),
    });

  const handleClearHist = () => {
    setFiltrosHist(emptyFiltrosHist);
    setFiltrosHistAplicados(emptyFiltrosHist);
  };

  // Case-insensitive: se aplica a los movimientos de la caja abierta y a los
  // del detalle del historial (misma clase de datos).
  const filtrarMovimientos = (movs: MovimientoCaja[]): MovimientoCaja[] => {
    const f = filtrosMovAplicados;
    return movs.filter((m) => {
      if (f.tipo && !m.tipoMovimiento.toLocaleLowerCase().includes(f.tipo.toLocaleLowerCase()))
        return false;
      if (
        f.responsable &&
        !m.usuarioNombre.toLocaleLowerCase().includes(f.responsable.toLocaleLowerCase())
      )
        return false;
      return true;
    });
  };

  const historialFiltrado = historial.filter((c) => {
    const f = filtrosHistAplicados;
    if (f.numero && !String(c.id).includes(f.numero)) return false;
    if (f.estado) {
      const estado = c.abierta ? "abierta" : "cerrada";
      if (!estado.includes(f.estado.toLocaleLowerCase())) return false;
    }
    return true;
  });

  const movimientosAbiertos = cajaAbierta ? filtrarMovimientos(cajaAbierta.movimientos) : [];
  // Los filtros de movimientos aplican sólo a la caja abierta: el detalle
  // del historial se muestra tal cual, sin filtros ocultos.
  const movimientosDetalle = detalle ? detalle.movimientos : [];

  const renderMovimientos = (movs: MovimientoCaja[]) => (
    <table className="min-w-full divide-y divide-gray-200">
      <thead className="bg-gray-50">
        <tr>
          <th className="px-3 py-2 text-left text-sm font-semibold text-gray-700">Fecha</th>
          <th className="px-3 py-2 text-left text-sm font-semibold text-gray-700">Tipo</th>
          <th className="px-3 py-2 text-left text-sm font-semibold text-gray-700">Descripción</th>
          <th className="px-3 py-2 text-left text-sm font-semibold text-gray-700">Responsable</th>
          <th className="px-3 py-2 text-right text-sm font-semibold text-gray-700">Monto</th>
        </tr>
      </thead>
      <tbody className="divide-y divide-gray-100">
        {movs.map((m) => (
          <tr key={m.id} className="hover:bg-gray-50">
            <td className="px-3 py-2 text-sm text-gray-900">{fmtFecha(m.fecha)}</td>
            <td className="px-3 py-2 text-sm">
              <span
                className={`inline-block rounded-full px-2 py-0.5 text-xs font-medium ${
                  m.tipoMovimiento === "Ingreso"
                    ? "bg-green-100 text-green-700"
                    : "bg-red-100 text-red-700"
                }`}
              >
                {m.tipoMovimiento}
              </span>
            </td>
            <td className="px-3 py-2 text-sm text-gray-600">{m.descripcion || "—"}</td>
            <td className="px-3 py-2 text-sm text-gray-600">{m.usuarioNombre}</td>
            <td className="px-3 py-2 text-sm text-gray-900 text-right">{fmtMoney(m.monto)}</td>
          </tr>
        ))}
      </tbody>
    </table>
  );

  return (
    <div>
      <div className="flex items-center justify-between mb-4">
        <h1 className="text-2xl font-bold text-black">Caja</h1>
        {cajaAbierta && !showCierre && puedeCerrar && (
          <button
            onClick={abrirCierre}
            className="bg-red-600 text-white px-4 py-2 rounded-md hover:bg-red-700 transition-colors text-sm"
          >
            Cerrar caja
          </button>
        )}
      </div>

      {loading && <p className="text-gray-600">Cargando caja...</p>}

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

      {formError && (
        <p className="text-red-600 bg-red-50 border border-red-200 rounded-md p-3 mb-4 text-sm">
          {formError}
        </p>
      )}

      {/* Sin caja abierta → apertura (RF-051) */}
      {!loading && !cajaAbierta && !showCierre && tienePermiso("caja.abrir") && (
        <div className="mb-6 bg-white border border-gray-200 rounded-lg p-4 max-w-md">
          <h2 className="text-lg font-semibold text-gray-800 mb-3">Abrir caja</h2>
          <label htmlFor="caja-monto" className="block text-sm font-medium text-gray-700 mb-1">
            Monto inicial *
          </label>
          <input
            id="caja-monto"
            type="number"
            min={0}
            step="0.01"
            value={montoApertura}
            onChange={(e) => setMontoApertura(e.target.value)}
            onKeyDown={(e) => e.key === "Enter" && handleAbrir()}
            className="w-full px-3 py-2 border border-gray-300 rounded-md text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500 mb-3"
            placeholder="Ej: 1000"
          />
          <button
            onClick={handleAbrir}
            disabled={abriendo}
            className="bg-blue-600 text-white px-4 py-2 rounded-md hover:bg-blue-700 transition-colors text-sm disabled:opacity-50"
          >
            {abriendo ? "Abriendo..." : "Abrir caja"}
          </button>
        </div>
      )}

      {/* Sin caja abierta y sin permiso para abrirla → explicar por qué */}
      {!loading && !cajaAbierta && !showCierre && !tienePermiso("caja.abrir") && (
        <div className="mb-6 bg-amber-50 border border-amber-200 rounded-lg p-4 max-w-md">
          <p className="text-sm text-amber-800">
            No hay ninguna caja abierta y tu rol no tiene el permiso{" "}
            <span className="font-mono">caja.abrir</span> para abrirla. Solicitá
            a un administrador que abra la caja para poder operar.
          </p>
        </div>
      )}

      {/* Caja abierta: resumen (RF-055) + movimientos (RF-052) + cierre (RF-056/057) */}
      {!loading && cajaAbierta && (
        <div className="mb-6 bg-white border border-gray-200 rounded-lg p-4">
          <div className="flex items-center justify-between mb-3">
            <h2 className="text-lg font-semibold text-gray-800">
              Caja #{cajaAbierta.id} — abierta {fmtFecha(cajaAbierta.fechaApertura)}
            </h2>
            <span className="text-sm text-gray-600">
              Apertura: {cajaAbierta.usuarioAperturaNombre}
            </span>
          </div>

          {/* Resumen RF-055 con la fórmula del RoadMap §13 */}
          <div className="grid grid-cols-2 md:grid-cols-4 gap-3 mb-4">
            <div className="bg-gray-50 rounded-md p-3">
              <p className="text-xs text-gray-500">Monto inicial</p>
              <p className="text-lg font-semibold text-gray-900">{fmtMoney(cajaAbierta.montoInicial)}</p>
            </div>
            <div className="bg-green-50 rounded-md p-3">
              <p className="text-xs text-gray-600">Ingresos</p>
              <p className="text-lg font-semibold text-green-700">{fmtMoney(cajaAbierta.totalIngresos)}</p>
            </div>
            <div className="bg-red-50 rounded-md p-3">
              <p className="text-xs text-gray-600">Egresos</p>
              <p className="text-lg font-semibold text-red-700">{fmtMoney(cajaAbierta.totalEgresos)}</p>
            </div>
            <div className="bg-blue-50 rounded-md p-3">
              <p className="text-xs text-gray-600">Saldo (inicial + ingresos − egresos)</p>
              <p className="text-lg font-semibold text-blue-800">{fmtMoney(cajaAbierta.saldoCalculado)}</p>
            </div>
          </div>

          {/* Registro de movimientos (RF-052): caja.movimientos o caja.abrir */}
          {puedeRegistrar && !showCierre && (
            <div className="flex flex-wrap items-end gap-3 border-t border-gray-200 pt-3">
              <div>
                <label htmlFor="mov-tipo" className="block text-xs text-gray-600 mb-1">
                  Tipo
                </label>
                <select
                  id="mov-tipo"
                  value={movimiento.tipoMovimiento}
                  onChange={(e) => setMovimiento({ ...movimiento, tipoMovimiento: e.target.value })}
                  className="px-2 py-1.5 border border-gray-300 rounded-md text-sm text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
                >
                  <option value="Ingreso">Ingreso</option>
                  <option value="Egreso">Egreso</option>
                </select>
              </div>
              <div>
                <label htmlFor="mov-monto" className="block text-xs text-gray-600 mb-1">
                  Monto *
                </label>
                <input
                  id="mov-monto"
                  type="number"
                  min={0.01}
                  step="0.01"
                  value={movimiento.monto}
                  onChange={(e) => setMovimiento({ ...movimiento, monto: e.target.value })}
                  className="w-28 px-2 py-1.5 border border-gray-300 rounded-md text-sm text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
                />
              </div>
              <div className="flex-1 min-w-40">
                <label htmlFor="mov-desc" className="block text-xs text-gray-600 mb-1">
                  Descripción
                </label>
                <input
                  id="mov-desc"
                  type="text"
                  maxLength={200}
                  value={movimiento.descripcion}
                  onChange={(e) => setMovimiento({ ...movimiento, descripcion: e.target.value })}
                  className="w-full px-2 py-1.5 border border-gray-300 rounded-md text-sm text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
                  placeholder="Ej: Insumos, Cobro proveedor..."
                />
              </div>
              <button
                onClick={handleRegistrarMovimiento}
                disabled={registrando}
                className="bg-blue-600 text-white px-4 py-1.5 rounded-md hover:bg-blue-700 transition-colors text-sm disabled:opacity-50"
              >
                {registrando ? "Registrando..." : "Registrar"}
              </button>
            </div>
          )}

          {/* Cierre (RF-056 / RF-057) */}
          {showCierre && (
            <div className="border-t border-gray-200 pt-3 flex flex-wrap items-end gap-3">
              <div>
                <label htmlFor="cierre-monto" className="block text-sm font-medium text-gray-700 mb-1">
                  Monto final informado (físico) *
                </label>
                <input
                  id="cierre-monto"
                  type="number"
                  min={0}
                  step="0.01"
                  value={montoFinal}
                  onChange={(e) => setMontoFinal(e.target.value)}
                  className="w-40 px-3 py-2 border border-gray-300 rounded-md text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
                  placeholder="Ej: 1280"
                />
              </div>
              <button
                onClick={handleCerrar}
                disabled={cerrando}
                className="bg-red-600 text-white px-4 py-2 rounded-md hover:bg-red-700 transition-colors text-sm disabled:opacity-50"
              >
                {cerrando ? "Cerrando..." : "Confirmar cierre"}
              </button>
              <button
                onClick={() => {
                  setShowCierre(false);
                  setMontoFinal("");
                  setFormError(null);
                }}
                disabled={cerrando}
                className="bg-gray-200 text-gray-700 px-4 py-2 rounded-md hover:bg-gray-300 transition-colors text-sm"
              >
                Cancelar
              </button>
              <span className="text-xs text-gray-500">
                Saldo calculado: {fmtMoney(cajaAbierta.saldoCalculado)} — la diferencia se
                informa tras el cierre
              </span>
            </div>
          )}

          {!showCierre && (
            /* Búsqueda de movimientos (client-side, se aplica también en el
               detalle del historial; los totales salen del servidor) */
            <div className="mt-4 border border-gray-200 rounded-lg p-3">
            <h3 className="text-sm font-semibold text-gray-700 mb-3">
              Buscar movimientos
            </h3>
            <div className="grid grid-cols-1 md:grid-cols-3 gap-3">
              <div>
                <label htmlFor="f-mov-tipo" className="block text-xs font-medium text-gray-600 mb-1">
                  Tipo
                </label>
                <select
                  id="f-mov-tipo"
                  value={filtrosMov.tipo}
                  onChange={(e) => setFiltrosMov({ ...filtrosMov, tipo: e.target.value })}
                  onKeyDown={(e) => e.key === "Enter" && handleSearchMov()}
                  className="w-full px-2 py-1.5 border border-gray-300 rounded-md text-sm text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
                >
                  <option value="Ingreso">Ingreso</option>
                  <option value="Egreso">Egreso</option>
                </select>
              </div>
              <div>
                <label htmlFor="f-mov-resp" className="block text-xs font-medium text-gray-600 mb-1">
                  Responsable
                </label>
                <input
                  id="f-mov-resp"
                  type="text"
                  value={filtrosMov.responsable}
                  onChange={(e) => setFiltrosMov({ ...filtrosMov, responsable: e.target.value })}
                  onKeyDown={(e) => e.key === "Enter" && handleSearchMov()}
                  className="w-full px-2 py-1.5 border border-gray-300 rounded-md text-sm text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
                  placeholder="Buscar por responsable"
                />
              </div>
            </div>
            <div className="flex gap-2 mt-3">
              <button
                onClick={handleSearchMov}
                className="bg-blue-600 text-white px-4 py-1.5 rounded-md hover:bg-blue-700 transition-colors text-sm"
              >
                Buscar
              </button>
              <button
                onClick={handleClearMov}
                className="bg-gray-200 text-gray-700 px-4 py-1.5 rounded-md hover:bg-gray-300 transition-colors text-sm"
              >
                Limpiar
              </button>
            </div>
            </div>
          )}

          {cajaAbierta.movimientos.length > 0 && movimientosAbiertos.length === 0 && (
            <p className="mt-3 text-sm text-gray-600">No hay resultados para la búsqueda.</p>
          )}

          {movimientosAbiertos.length > 0 && (
            <div className="mt-4 overflow-x-auto rounded-lg border border-gray-200">
              {renderMovimientos(movimientosAbiertos)}
            </div>
          )}
        </div>
      )}

      {/* Detalle del historial (RF-054 / RF-058) */}
      {detalle && (
        <div ref={detalleRef} className="mb-6 bg-white border border-gray-200 rounded-lg p-4">
          <div className="flex items-center justify-between mb-3">
            <h2 className="text-lg font-semibold text-gray-800">
              Caja #{detalle.id} — {fmtFecha(detalle.fechaApertura)}
              {detalle.fechaCierre ? ` → ${fmtFecha(detalle.fechaCierre)}` : " (abierta)"}
            </h2>
            <button
              onClick={() => setDetalle(null)}
              className="text-sm text-gray-600 hover:text-gray-800"
            >
              Cerrar
            </button>
          </div>
          <p className="text-sm text-gray-600 mb-3">
            Inicial {fmtMoney(detalle.montoInicial)} · Ingresos {fmtMoney(detalle.totalIngresos)} ·
            Egresos {fmtMoney(detalle.totalEgresos)} · Saldo {fmtMoney(detalle.saldoCalculado)}
            {detalle.montoFinal != null && <> · Informado {fmtMoney(detalle.montoFinal)}</>}
            {detalle.diferencia != null && (
              <>
                {" "}
                · Diferencia{" "}
                <strong className={detalle.diferencia === 0 ? "text-green-700" : "text-red-600"}>
                  {fmtMoney(detalle.diferencia)}
                </strong>
              </>
            )}
          </p>
          {detalle.movimientos.length > 0 ? (
            movimientosDetalle.length > 0 ? (
              <div className="overflow-x-auto rounded-lg border border-gray-200">
                {renderMovimientos(movimientosDetalle)}
              </div>
            ) : (
              <p className="text-sm text-gray-600">No hay resultados para la búsqueda.</p>
            )
          ) : (
            <p className="text-sm text-gray-500">Sin movimientos en este período.</p>
          )}
        </div>
      )}

      {/* Historial (RF-058) */}
      <div className="bg-white border border-gray-200 rounded-lg p-4">
        <h2 className="text-lg font-semibold text-gray-800 mb-3">Historial de cajas</h2>

        {/* Búsqueda en el historial (client-side) */}
        <div className="mb-4 border border-gray-200 rounded-lg p-3">
          <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
            <div>
              <label htmlFor="f-hist-numero" className="block text-xs font-medium text-gray-600 mb-1">
                Número de caja
              </label>
              <input
                id="f-hist-numero"
                type="text"
                value={filtrosHist.numero}
                onChange={(e) => setFiltrosHist({ ...filtrosHist, numero: e.target.value })}
                onKeyDown={(e) => e.key === "Enter" && handleSearchHist()}
                className="w-full px-2 py-1.5 border border-gray-300 rounded-md text-sm text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
                placeholder="Ej: 3"
              />
            </div>
            <div>
              <label htmlFor="f-hist-estado" className="block text-xs font-medium text-gray-600 mb-1">
                Estado
              </label>
              <input
                id="f-hist-estado"
                type="text"
                value={filtrosHist.estado}
                onChange={(e) => setFiltrosHist({ ...filtrosHist, estado: e.target.value })}
                onKeyDown={(e) => e.key === "Enter" && handleSearchHist()}
                className="w-full px-2 py-1.5 border border-gray-300 rounded-md text-sm text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
                placeholder="abierta o cerrada"
              />
            </div>
          </div>
          <div className="flex gap-2 mt-3">
            <button
              onClick={handleSearchHist}
              className="bg-blue-600 text-white px-4 py-1.5 rounded-md hover:bg-blue-700 transition-colors text-sm"
            >
              Buscar
            </button>
            <button
              onClick={handleClearHist}
              className="bg-gray-200 text-gray-700 px-4 py-1.5 rounded-md hover:bg-gray-300 transition-colors text-sm"
            >
              Limpiar
            </button>
          </div>
        </div>

        {!loading && historial.length === 0 && (
          <p className="text-gray-600">No hay cajas registradas.</p>
        )}
        {!loading && historial.length > 0 && historialFiltrado.length === 0 && (
          <p className="text-gray-600">No hay resultados para la búsqueda.</p>
        )}
        {!loading && historialFiltrado.length > 0 && (
          <div className="overflow-x-auto">
            <table className="min-w-full divide-y divide-gray-200">
              <thead className="bg-gray-50">
                <tr>
                  <th className="px-3 py-2 text-left text-sm font-semibold text-gray-700">#</th>
                  <th className="px-3 py-2 text-left text-sm font-semibold text-gray-700">Apertura</th>
                  <th className="px-3 py-2 text-left text-sm font-semibold text-gray-700">Cierre</th>
                  <th className="px-3 py-2 text-right text-sm font-semibold text-gray-700">Inicial</th>
                  <th className="px-3 py-2 text-right text-sm font-semibold text-gray-700">Final</th>
                  <th className="px-3 py-2 text-right text-sm font-semibold text-gray-700">Diferencia</th>
                  <th className="px-3 py-2 text-center text-sm font-semibold text-gray-700">Estado</th>
                  <th className="px-3 py-2 text-right text-sm font-semibold text-gray-700">Acciones</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-gray-100">
                {historialFiltrado.map((c) => (
                  <tr key={c.id} className="hover:bg-gray-50">
                    <td className="px-3 py-2 text-sm text-gray-900 font-mono">{c.id}</td>
                    <td className="px-3 py-2 text-sm text-gray-900">{fmtFecha(c.fechaApertura)}</td>
                    <td className="px-3 py-2 text-sm text-gray-600">
                      {c.fechaCierre ? fmtFecha(c.fechaCierre) : "—"}
                    </td>
                    <td className="px-3 py-2 text-sm text-gray-900 text-right">
                      {fmtMoney(c.montoInicial)}
                    </td>
                    <td className="px-3 py-2 text-sm text-gray-900 text-right">
                      {c.montoFinal != null ? fmtMoney(c.montoFinal) : "—"}
                    </td>
                    <td className="px-3 py-2 text-sm text-right">
                      {c.diferencia != null ? (
                        <span className={c.diferencia === 0 ? "text-green-700" : "text-red-600"}>
                          {fmtMoney(c.diferencia)}
                        </span>
                      ) : (
                        "—"
                      )}
                    </td>
                    <td className="px-3 py-2 text-center text-sm">
                      <span
                        className={`inline-block rounded-full px-2 py-0.5 text-xs font-medium ${
                          c.abierta
                            ? "bg-green-100 text-green-700"
                            : "bg-gray-100 text-gray-500"
                        }`}
                      >
                        {c.abierta ? "Abierta" : "Cerrada"}
                      </span>
                    </td>
                    <td className="px-3 py-2 text-sm text-right">
                      <button
                        onClick={() => verDetalle(c.id)}
                        className="text-blue-600 hover:text-blue-800"
                      >
                        Ver detalle
                      </button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>
    </div>
  );
}
