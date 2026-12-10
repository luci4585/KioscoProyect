/**
 * Semilla reproducible de productos comerciales — KioscoProyect
 *
 * Usa la API real del sistema (mismos endpoints, validadores y reglas que
 * cualquier alta manual). Idempotente: comprueba el código antes de crear y
 * nunca sobrescribe productos, relaciones, existencias, compras, ventas,
 * pagos ni movimientos ya registrados.
 *
 * Las cantidades de APERTURA son inventario inicial de apertura: se cargan
 * con POST /api/Stock/ingreso y NO generan compra, deuda ni movimiento de
 * caja. Son datos de demostración, no cotizaciones reales.
 *
 * Uso:
 *   node scripts/seed-kiosco.mjs            # aplica lo que falte
 *   node scripts/seed-kiosco.mjs --check    # sólo verifica, no escribe
 *
 * Variables opcionales:
 *   KIOSCO_API_URL, KIOSCO_ADMIN_UID, KIOSCO_ID_TOKEN
 */

import { execSync } from "node:child_process";
import { readFileSync } from "node:fs";
import { createSign, createPrivateKey } from "node:crypto";
import { fileURLToPath } from "node:url";
import { resolve } from "node:path";

const REPO = resolve(fileURLToPath(new URL("..", import.meta.url)));
const API = process.env.KIOSCO_API_URL || "http://localhost:5009";
const SOLO_VERIFICAR = process.argv.includes("--check");

// Inventario inicial de apertura (unidades). NO es una compra.
const PRODUCTOS = [
  { codigo: "KIO-BEB-011", nombre: "Pepsi 500ml",                 rubro: "Bebidas",   proveedor: "Bebidas del Sur",        costo: 950,  precioVenta: 1700, minimo: 6, apertura: 24, precioCompra: 950 },
  { codigo: "KIO-BEB-012", nombre: "Sprite 500ml",                rubro: "Bebidas",   proveedor: "Bebidas del Sur",        costo: 900,  precioVenta: 1650, minimo: 6, apertura: 18, precioCompra: 900 },
  { codigo: "KIO-BEB-013", nombre: "Agua Villa del Sur 600ml",    rubro: "Bebidas",   proveedor: "Bebidas del Sur",        costo: 600,  precioVenta: 1100, minimo: 6, apertura: 30, precioCompra: 600 },
  { codigo: "KIO-BEB-014", nombre: "Jugo Baggio Naranja 1L",      rubro: "Bebidas",   proveedor: "Bebidas del Sur",        costo: 1300, precioVenta: 2200, minimo: 6, apertura: 24, precioCompra: 1300 },
  { codigo: "KIO-LAC-015", nombre: "Leche La Serenísima 1L",     rubro: "Lácteos",   proveedor: "Bebidas del Sur",        costo: 1400, precioVenta: 2100, minimo: 6, apertura: 20, precioCompra: 1400 },
  { codigo: "KIO-GOL-021", nombre: "Chocolinas 118g",             rubro: "Golosinas", proveedor: "Golosinas Buenos Aires", costo: 1100, precioVenta: 1900, minimo: 5, apertura: 20, precioCompra: 1100 },
  { codigo: "KIO-GOL-022", nombre: "Galletitas Bagley Surtidas",  rubro: "Golosinas", proveedor: "Golosinas Buenos Aires", costo: 1400, precioVenta: 2300, minimo: 4, apertura: 15, precioCompra: 1400 },
  { codigo: "KIO-GOL-023", nombre: "Chocolate Milka 90g",         rubro: "Golosinas", proveedor: "Golosinas Buenos Aires", costo: 2200, precioVenta: 3600, minimo: 4, apertura: 15, precioCompra: 2200 },
  { codigo: "KIO-GOL-024", nombre: "Gomitas Mogul 500g",          rubro: "Golosinas", proveedor: "Golosinas Buenos Aires", costo: 1800, precioVenta: 2900, minimo: 4, apertura: 14, precioCompra: 1800 },
  { codigo: "KIO-SNK-031", nombre: "Palitos Salados Arcor 100g",  rubro: "Snacks",    proveedor: "Snacks Andinos",         costo: 900,  precioVenta: 1600, minimo: 5, apertura: 18, precioCompra: 900 },
  { codigo: "KIO-SNK-032", nombre: "Maní La Pehuén 200g",        rubro: "Snacks",    proveedor: "Snacks Andinos",         costo: 1500, precioVenta: 2500, minimo: 4, apertura: 12, precioCompra: 1500 },
  { codigo: "KIO-YER-041", nombre: "Yerba Taragüi 500g",         rubro: "Almacén",   proveedor: "Mercadería del Plata",   costo: 2800, precioVenta: 4200, minimo: 3, apertura: 12, precioCompra: 2800 },
  { codigo: "KIO-CAF-042", nombre: "Café Cabrales Molido 250g",   rubro: "Almacén",   proveedor: "Café del Litoral",       costo: 3500, precioVenta: 5500, minimo: 3, apertura: 10, precioCompra: 3500 },
  { codigo: "KIO-LIM-051", nombre: "Detergente Magistral 750ml",  rubro: "Limpieza",  proveedor: "Limpieza Hogar SRL",     costo: 1600, precioVenta: 2700, minimo: 4, apertura: 12, precioCompra: 1600 },
  { codigo: "KIO-ALM-061", nombre: "Papel Higienol 4u",           rubro: "Almacén",   proveedor: "Insumos Kiosco Express", costo: 2100, precioVenta: 3400, minimo: 4, apertura: 16, precioCompra: 2100 },
];

function b64url(x) {
  return Buffer.from(x).toString("base64").replace(/=/g, "").replace(/\+/g, "-").replace(/\//g, "_");
}

function serviceAccount() {
  const salida = execSync("dotnet user-secrets list", {
    cwd: resolve(REPO, "Backend/Kiosco.API"), encoding: "utf8"
  });
  const m = salida.match(/Firebase:ServiceAccountJsonBase64\s*=\s*(\S+)/);
  if (!m) throw new Error("ServiceAccount no disponible en User Secrets");
  return JSON.parse(Buffer.from(m[1], "base64").toString("utf8"));
}

function apiKey() {
  const env = readFileSync(resolve(REPO, "frontend/.env.local"), "utf8");
  const m = env.match(/NEXT_PUBLIC_FIREBASE_API_KEY\s*=\s*(\S+)/);
  if (!m) throw new Error("NEXT_PUBLIC_FIREBASE_API_KEY no encontrada");
  return m[1];
}

async function token() {
  if (process.env.KIOSCO_ID_TOKEN) return process.env.KIOSCO_ID_TOKEN;
  const sa = serviceAccount();
  const uid = process.env.KIOSCO_ADMIN_UID || "Qbfow4aLViYLoRiK6ivwlQD05BN2";
  const ahora = Math.floor(Date.now() / 1000);
  const header = b64url(JSON.stringify({ alg: "RS256", typ: "JWT" }));
  const payload = b64url(JSON.stringify({
    iss: sa.client_email, sub: sa.client_email, uid,
    aud: "https://identitytoolkit.googleapis.com/google.identity.identitytoolkit.v1.IdentityToolkit",
    iat: ahora, exp: ahora + 3600
  }));
  const firmador = createSign("RSA-SHA256");
  firmador.update(`${header}.${payload}`);
  const jwt = `${header}.${payload}.${b64url(firmador.sign(createPrivateKey(sa.private_key)))}`;
  const r = await fetch(
    "https://identitytoolkit.googleapis.com/v1/accounts:signInWithCustomToken?key=" + apiKey(),
    { method: "POST", headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ token: jwt, returnSecureToken: true }) }
  );
  if (!r.ok) throw new Error("No se pudo obtener token de administrador: " + r.status);
  return (await r.json()).idToken;
}

let TOKEN;
async function peticion(method, ruta, body) {
  const r = await fetch(API + ruta, {
    method,
    headers: { "Content-Type": "application/json", Authorization: `Bearer ${TOKEN}` },
    body: body === undefined ? undefined : JSON.stringify(body)
  });
  const texto = await r.text();
  let datos = null;
  try { datos = texto ? JSON.parse(texto) : null; } catch { datos = texto; }
  if (!r.ok) throw new Error(`${method} ${ruta} -> ${r.status}: ${JSON.stringify(datos).slice(0, 240)}`);
  return datos;
}

(async () => {
  TOKEN = await token();
  const rubros = await peticion("GET", "/api/Rubros");
  const proveedores = await peticion("GET", "/api/Proveedores");
  const porRubro = new Map(rubros.map(r => [r.nombre, r.id]));
  const porProveedor = new Map(proveedores.map(p => [p.razonSocial, p.id]));

  let creados = 0, omitidos = 0, diferencias = 0, errores = 0;
  const totalApertura = PRODUCTOS.reduce((s, p) => s + p.apertura, 0);

  console.log(`== Semilla: ${PRODUCTOS.length} productos | apertura total ${totalApertura} u. | modo ${SOLO_VERIFICAR ? "check" : "apply"} ==`);

  for (const p of PRODUCTOS) {
    try {
      const rubroId = porRubro.get(p.rubro);
      const proveedorId = porProveedor.get(p.proveedor);
      if (!rubroId) throw new Error(`rubro '${p.rubro}' no encontrado`);
      if (!proveedorId) throw new Error(`proveedor '${p.proveedor}' no encontrado`);
      if (!(p.precioVenta > p.costo && p.costo > 0))
        throw new Error(`precio/costo incoherentes en ${p.codigo}`);

      const existentes = await peticion("GET", `/api/Productos/buscar?codigo=${encodeURIComponent(p.codigo)}`);
      if (existentes.length > 0) {
        const actual = existentes[0];
        const problemas = [];
        if (Number(actual.precioVenta) !== p.precioVenta) problemas.push("precioVenta");
        if (Number(actual.costo) !== p.costo) problemas.push("costo");
        if (Number(actual.stockMinimo) !== p.minimo) problemas.push("stockMinimo");
        if (actual.rubroNombre !== p.rubro) problemas.push("rubro");
        const relacion = (actual.proveedorPrecios || []).find(x => x.proveedorId === proveedorId);
        if (!relacion) problemas.push("relación proveedor");
        else if (relacion.precioCompra == null || Number(relacion.precioCompra) !== p.precioCompra)
          problemas.push("precioCompra");
        if (problemas.length) {
          diferencias++;
          console.log(`  DIFERENCIA ${p.codigo}: ${problemas.join(", ")} (no se sobrescribe)`);
        } else {
          console.log(`  YA EXISTE  ${p.codigo} (sin cambios)`);
        }
        omitidos++;
        continue;
      }

      if (SOLO_VERIFICAR) {
        console.log(`  FALTARÍA   ${p.codigo}`);
        omitidos++;
        continue;
      }

      const creado = await peticion("POST", "/api/Productos", {
        nombre: p.nombre,
        descripcion: null,
        codigo: p.codigo,
        rubroId,
        precioVenta: p.precioVenta,
        costo: p.costo,
        stockMinimo: p.minimo,
        proveedorPrecios: [{ proveedorId, precioCompra: p.precioCompra }]
      });
      await peticion("POST", "/api/Stock/ingreso", { productoId: creado.id, cantidad: p.apertura });

      const verificado = await peticion("GET", `/api/Productos/buscar?codigo=${encodeURIComponent(p.codigo)}`);
      const v = verificado[0];
      const relacion = (v?.proveedorPrecios || []).find(x => x.proveedorId === proveedorId);
      if (!v || Number(v.stockActual) !== p.apertura || !relacion ||
          Number(relacion.precioCompra) !== p.precioCompra)
        throw new Error("verificación posterior falló");
      creados++;
      console.log(`  CREADO     ${p.codigo} | apertura ${p.apertura} u. | ${p.proveedor}`);
    } catch (e) {
      errores++;
      console.log(`  ERROR      ${p.codigo}: ${e.message}`);
    }
  }

  console.log(`== Resultado: creados=${creados} omitidos=${omitidos} diferencias=${diferencias} errores=${errores} ==`);
  if (errores || diferencias) process.exit(1);
})().catch(e => { console.error("FATAL: " + e.message); process.exit(1); });
