"use client";

import { useCallback, useEffect, useState } from "react";
import { api } from "@/services/api";
import { useAuth } from "@/lib/AuthProvider";
import { Usuario } from "@/types";

interface FormData {
  email: string;
  firebaseUid: string;
  nombreUsuario: string;
}

const emptyForm: FormData = { email: "", firebaseUid: "", nombreUsuario: "" };

interface RolBasico {
  id: number;
  nombre: string;
}

/**
 * Administración de usuarios (sólo Administrador): consultar (activos y dados
 * de baja), crear desde una identidad de Firebase ya existente, activar,
 * desactivar y cambiar el rol. El backend exige usuarios.gestionar en todos
 * los endpoints; aquí sólo se replica esa visibilidad.
 */
export default function UsuariosPage() {
  const { user, tienePermiso } = useAuth();
  const esGestor = tienePermiso("usuarios.gestionar");

  const [usuarios, setUsuarios] = useState<Usuario[]>([]);
  const [roles, setRoles] = useState<RolBasico[]>([]);
  const [loading, setLoading] = useState<boolean>(tienePermiso("usuarios.gestionar"));
  const [error, setError] = useState<string | null>(null);
  const [info, setInfo] = useState<string | null>(null);

  const [incluirInactivos, setIncluirInactivos] = useState(false);
  const [showForm, setShowForm] = useState(false);
  const [form, setForm] = useState<FormData>(emptyForm);
  const [saving, setSaving] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);

  const cargar = useCallback(async (conBajas: boolean) => {
    setLoading(true);
    try {
      const data = await api.get<Usuario[]>(
        conBajas ? "/api/Usuarios?incluirInactivos=true" : "/api/Usuarios"
      );
      setUsuarios(data);
      setError(null);
    } catch (err) {
      setError(err instanceof Error ? err.message : "Error al cargar los usuarios");
    } finally {
      setLoading(false);
    }
  }, []);

  // El shell ya resuelve la sesión antes de montar la página, así que el
  // estado inicial conoce el permiso. El fetch va encadenado en el efecto
  // (patrón del proyecto): sin setState directo dentro del mismo.
  useEffect(() => {
    if (!esGestor) return;
    api
      .get<Usuario[]>(
        incluirInactivos ? "/api/Usuarios?incluirInactivos=true" : "/api/Usuarios"
      )
      .then(setUsuarios)
      .catch((err) =>
        setError(err instanceof Error ? err.message : "Error al cargar los usuarios")
      )
      .finally(() => setLoading(false));
    api
      .get<RolBasico[]>("/api/Usuarios/roles")
      .then(setRoles)
      .catch(() => undefined);
  }, [esGestor, incluirInactivos]);

  const mostrarInfo = (mensaje: string) => {
    setInfo(mensaje);
    setTimeout(() => setInfo(null), 4000);
  };

  const handleSubmit = async () => {
    setFormError(null);
    if (!form.email.trim()) return setFormError("El correo es requerido.");
    if (!form.firebaseUid.trim()) return setFormError("El UID de Firebase es requerido.");

    setSaving(true);
    try {
      const creado = await api.post<Usuario>("/api/Usuarios/desde-firebase", {
        email: form.email.trim(),
        firebaseUid: form.firebaseUid.trim(),
        nombreUsuario: form.nombreUsuario.trim() || null,
      });
      setForm(emptyForm);
      setShowForm(false);
      mostrarInfo(
        `Usuario "${creado.nombre} ${creado.apellido}" creado con rol Empleado; ` +
          "asígnele el rol deseado en la fila correspondiente."
      );
      await cargar(incluirInactivos);
    } catch (err) {
      setFormError(err instanceof Error ? err.message : "Error al crear el usuario");
    } finally {
      setSaving(false);
    }
  };

  const cambiarRol = async (usuario: Usuario, rolId: number) => {
    if (rolId === usuario.rolId) return;
    if (!confirm(`¿Cambiar el rol de "${usuario.nombre} ${usuario.apellido}"?`)) {
      await cargar(incluirInactivos); // reintenta el select al valor original
      return;
    }
    setError(null);
    try {
      await api.put(`/api/Usuarios/${usuario.id}/rol`, { rolId });
      mostrarInfo(`Rol de "${usuario.nombre} ${usuario.apellido}" actualizado.`);
      await cargar(incluirInactivos);
    } catch (err) {
      setError(err instanceof Error ? err.message : "Error al cambiar el rol");
      await cargar(incluirInactivos);
    }
  };

  const activar = async (usuario: Usuario) => {
    setError(null);
    try {
      await api.put(`/api/Usuarios/${usuario.id}/activar`, {});
      mostrarInfo(`Usuario "${usuario.nombre} ${usuario.apellido}" reactivado.`);
      await cargar(incluirInactivos);
    } catch (err) {
      setError(err instanceof Error ? err.message : "Error al activar el usuario");
    }
  };

  const desactivar = async (usuario: Usuario) => {
    if (
      !confirm(
        `¿Dar de baja al usuario "${usuario.nombre} ${usuario.apellido}"?\n\n` +
          "No podrá iniciar sesión; su registro y su historial se conservan."
      )
    ) {
      return;
    }
    setError(null);
    try {
      await api.delete(`/api/Usuarios/${usuario.id}`);
      mostrarInfo(`Usuario "${usuario.nombre} ${usuario.apellido}" dado de baja.`);
      await cargar(incluirInactivos);
    } catch (err) {
      setError(err instanceof Error ? err.message : "Error al dar de baja el usuario");
    }
  };

  if (!esGestor) {
    return (
      <div>
        <h1 className="text-2xl font-bold text-black mb-4">Usuarios</h1>
        <p className="text-red-600 bg-red-50 border border-red-200 rounded-md p-3">
          No tenés permiso para gestionar usuarios.
        </p>
      </div>
    );
  }

  return (
    <div>
      <div className="flex items-center justify-between mb-4">
        <h1 className="text-2xl font-bold text-black">Usuarios</h1>
        <button
          onClick={() => {
            setForm(emptyForm);
            setFormError(null);
            setShowForm(!showForm);
          }}
          className="bg-blue-600 text-white px-4 py-2 rounded-md hover:bg-blue-700 transition-colors text-sm"
        >
          {showForm ? "Cancelar" : "Nuevo usuario"}
        </button>
      </div>

      {loading && <p className="text-gray-600">Cargando usuarios...</p>}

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

      {showForm && (
        <div className="mb-6 bg-white border border-gray-200 rounded-lg p-4">
          <h2 className="text-lg font-semibold text-gray-800 mb-3">Nuevo usuario</h2>
          <p className="text-xs text-gray-500 mb-3">
            La cuenta debe existir previamente en Firebase Authentication con el mismo
            correo: el servidor verifica el UID contra el correo antes de crear el
            registro. Se crea con rol Empleado y después se le asigna el rol deseado.
          </p>
          {formError && (
            <p className="text-red-600 text-sm mb-3">{formError}</p>
          )}
          <div className="grid grid-cols-1 md:grid-cols-3 gap-3">
            <div>
              <label htmlFor="u-email" className="block text-xs font-medium text-gray-600 mb-1">
                Correo *
              </label>
              <input
                id="u-email"
                type="email"
                value={form.email}
                onChange={(e) => setForm({ ...form, email: e.target.value })}
                className="w-full px-2 py-1.5 border border-gray-300 rounded-md text-sm text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
                placeholder="usuario@ejemplo.com"
              />
            </div>
            <div>
              <label htmlFor="u-uid" className="block text-xs font-medium text-gray-600 mb-1">
                UID de Firebase *
              </label>
              <input
                id="u-uid"
                type="text"
                value={form.firebaseUid}
                onChange={(e) => setForm({ ...form, firebaseUid: e.target.value })}
                className="w-full px-2 py-1.5 border border-gray-300 rounded-md text-sm text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
                placeholder="UID del usuario en Firebase"
              />
            </div>
            <div>
              <label htmlFor="u-nombre" className="block text-xs font-medium text-gray-600 mb-1">
                Nombre de usuario
              </label>
              <input
                id="u-nombre"
                type="text"
                maxLength={50}
                value={form.nombreUsuario}
                onChange={(e) => setForm({ ...form, nombreUsuario: e.target.value })}
                className="w-full px-2 py-1.5 border border-gray-300 rounded-md text-sm text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
                placeholder="Opcional: se deriva del correo"
              />
            </div>
          </div>
          <div className="flex gap-2 mt-3">
            <button
              onClick={handleSubmit}
              disabled={saving}
              className="bg-blue-600 text-white px-4 py-1.5 rounded-md hover:bg-blue-700 transition-colors text-sm disabled:opacity-50"
            >
              {saving ? "Creando..." : "Crear usuario"}
            </button>
            <button
              onClick={() => {
                setShowForm(false);
                setForm(emptyForm);
                setFormError(null);
              }}
              disabled={saving}
              className="bg-gray-200 text-gray-700 px-4 py-1.5 rounded-md hover:bg-gray-300 transition-colors text-sm"
            >
              Cancelar
            </button>
          </div>
        </div>
      )}

      <div className="mb-4 bg-white border border-gray-200 rounded-lg p-4">
        <label htmlFor="u-estado" className="block text-xs font-medium text-gray-600 mb-1">
          Estado
        </label>
        <select
          id="u-estado"
          value={incluirInactivos ? "todos" : "activos"}
          onChange={(e) => {
            setIncluirInactivos(e.target.value === "todos");
            setLoading(true);
          }}
          className="w-56 px-2 py-1.5 border border-gray-300 rounded-md text-sm text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
        >
          <option value="activos">Activos</option>
          <option value="todos">Activos y dados de baja</option>
        </select>
      </div>

      {!loading && usuarios.length === 0 && (
        <p className="text-gray-600">No hay usuarios registrados.</p>
      )}

      {!loading && usuarios.length > 0 && (
        <div className="overflow-x-auto rounded-lg border border-gray-200 bg-white">
          <table className="min-w-full divide-y divide-gray-200">
            <thead className="bg-gray-50">
              <tr>
                <th className="px-3 py-3 text-left text-sm font-semibold text-gray-700">Nombre</th>
                <th className="px-3 py-3 text-left text-sm font-semibold text-gray-700">Usuario</th>
                <th className="px-3 py-3 text-left text-sm font-semibold text-gray-700">Correo</th>
                <th className="px-3 py-3 text-left text-sm font-semibold text-gray-700">Rol</th>
                <th className="px-3 py-3 text-center text-sm font-semibold text-gray-700">Estado</th>
                <th className="px-3 py-3 text-right text-sm font-semibold text-gray-700">Acciones</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-gray-100">
              {usuarios.map((u) => (
                <tr key={u.id} className="hover:bg-gray-50">
                  <td className="px-3 py-2 text-sm text-gray-900">
                    {u.nombre} {u.apellido}
                  </td>
                  <td className="px-3 py-2 text-sm text-gray-600">{u.nombreUsuario ?? "—"}</td>
                  <td className="px-3 py-2 text-sm text-gray-600">{u.email}</td>
                  <td className="px-3 py-2 text-sm text-gray-900">
                    <select
                      value={u.rolId}
                      onChange={(e) => cambiarRol(u, Number(e.target.value))}
                      className="px-2 py-1 border border-gray-300 rounded-md text-sm text-gray-900 focus:outline-none focus:ring-2 focus:ring-blue-500"
                      aria-label={`Rol de ${u.nombre} ${u.apellido}`}
                    >
                      {roles.map((r) => (
                        <option key={r.id} value={r.id}>
                          {r.nombre}
                        </option>
                      ))}
                    </select>
                  </td>
                  <td className="px-3 py-2 text-center text-sm">
                    <span
                      className={`inline-block rounded-full px-2 py-0.5 text-xs font-medium ${
                        u.activo ? "bg-green-100 text-green-700" : "bg-gray-100 text-gray-500"
                      }`}
                    >
                      {u.activo ? "Activo" : "Baja"}
                    </span>
                  </td>
                  <td className="px-3 py-2 text-sm text-right whitespace-nowrap">
                    {u.activo ? (
                      // Sin auto-baja: evita que un administrador se deje fuera.
                      u.id !== user?.id && (
                        <button
                          onClick={() => desactivar(u)}
                          className="text-red-600 hover:text-red-800"
                        >
                          Desactivar
                        </button>
                      )
                    ) : (
                      <button
                        onClick={() => activar(u)}
                        className="text-blue-600 hover:text-blue-800"
                      >
                        Activar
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
