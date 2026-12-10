"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";
import { useAuth } from "@/lib/AuthProvider";

const menuItems = [
  { label: "Inicio", href: "/" },
  { label: "Rubros", href: "/rubros" },
  { label: "Productos", href: "/productos" },
  { label: "Proveedores", href: "/proveedores" },
  { label: "Stock", href: "/stock" },
  { label: "Compras", href: "/ingresos" },
  { label: "Ventas", href: "/ventas" },
  { label: "Caja", href: "/caja" },
  { label: "Informes", href: "/informes" },
];

export function Sidebar() {
  const pathname = usePathname();
  const { tienePermiso } = useAuth();

  // Sólo quien tiene usuarios.gestionar (Administrador) gestiona usuarios.
  const items = tienePermiso("usuarios.gestionar")
    ? [...menuItems, { label: "Usuarios", href: "/usuarios" }]
    : menuItems;

  return (
    <aside className="w-64 bg-white text-black border-r border-[#a5d4ff] flex flex-col">
      <div className="p-4 border-b border-[#a5d4ff]">
        <h1 className="text-xl font-bold text-black">Kiosco</h1>
        <p className="text-sm text-black">Sistema de Gestión</p>
      </div>
      <nav className="flex-1 p-4">
        <ul className="space-y-2">
          {items.map((item) => (
            <li key={item.href}>
              <Link
                href={item.href}
                className={`block px-3 py-2 rounded-md transition-colors ${
                  pathname === item.href
                    ? "bg-[#6cb6ec] text-black font-semibold"
                    : "text-black hover:bg-[#a5d4ff] hover:text-black"
                }`}
              >
                {item.label}
              </Link>
            </li>
          ))}
        </ul>
      </nav>
      <div className="p-4 border-t border-[#a5d4ff]">
        <p className="text-xs text-black">v0.1.0</p>
      </div>
    </aside>
  );
}
