"use client";

import { createContext, useContext, useEffect, useState, ReactNode } from "react";
import { User } from "firebase/auth";
import { onAuthStateChange } from "@/lib/auth";
import { api, ApiError } from "@/services/api";

export interface AuthUser {
  id: number;
  nombre: string;
  apellido: string;
  email: string;
  rolNombre: string;
  /** Códigos de permiso del rol (vacío si el backend no los envía). */
  permisos?: string[];
}

interface AuthContextType {
  firebaseUser: User | null;
  user: AuthUser | null;
  loading: boolean;
  signOut: () => Promise<void>;
  /** true si el rol activo del usuario tiene el código de permiso indicado. */
  tienePermiso: (codigo: string) => boolean;
}

const AuthContext = createContext<AuthContextType>({
  firebaseUser: null,
  user: null,
  loading: true,
  signOut: async () => {},
  tienePermiso: () => false,
});

export function AuthProvider({ children }: { children: ReactNode }) {
  const [firebaseUser, setFirebaseUser] = useState<User | null>(null);
  const [user, setUser] = useState<AuthUser | null>(null);
  const [loading, setLoading] = useState(true);

  useEffect(() => {
    const unsubscribe = onAuthStateChange(async (fbUser) => {
      setFirebaseUser(fbUser);

      if (fbUser) {
        try {
          const me = await api.get<AuthUser>("/api/auth/me");
          setUser(me);
        } catch (err) {
          // Acceso privado: el backend rechaza a los usuarios no autorizados.
          // 401 → UID inexistente / no autorizado en PostgreSQL.
          // 403 → usuario deshabilitado (baja lógica, RF-005).
          // En ambos casos se cierra la sesión de Firebase para que no
          // conserve acceso a la aplicación.
          // Los fallos transitorios de red y los errores internos (500)
          // NO provocan el cierre de sesión.
          if (err instanceof ApiError && (err.status === 401 || err.status === 403)) {
            const { signOut: fbSignOut } = await import("@/lib/auth");
            await fbSignOut();
            setFirebaseUser(null);
          }
          setUser(null);
        }
      } else {
        setUser(null);
      }

      setLoading(false);
    });

    return unsubscribe;
  }, []);

  const signOut = async () => {
    const { signOut: fbSignOut } = await import("@/lib/auth");
    await fbSignOut();
    setUser(null);
  };

  // Fail-closed: sin permisos en la respuesta (p. ej. API anterior) no se
  // muestra ninguna acción restringida; el backend es la autoridad real.
  const tienePermiso = (codigo: string) =>
    Array.isArray(user?.permisos) && user!.permisos!.includes(codigo);

  return (
    <AuthContext.Provider value={{ firebaseUser, user, loading, signOut, tienePermiso }}>
      {children}
    </AuthContext.Provider>
  );
}

export function useAuth() {
  return useContext(AuthContext);
}
