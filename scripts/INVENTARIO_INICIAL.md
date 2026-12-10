# Inventario inicial de apertura — KioscoProyect

Este documento registra el **origen de las existencias** que se usan como escenario de demostración.

## Concepto

- **Apertura / inventario inicial**: unidades cargadas con `POST /api/Stock/ingreso`.
  **No es una compra**: no genera deuda, no crea `IngresosMercaderia`, no genera movimiento de caja.
- **Existencia explicada por compras**: unidades incorporadas por `POST /api/IngresosMercaderia`
  (genera deuda en cuenta corriente y un detalle con `CostoUnitario`).
- `Producto.Costo` es el **costo de referencia vigente**, alimenta los informes de ganancia.
  **No se actualiza automáticamente** al registrar compras.
- `ProductoProveedor.PrecioCompra` es el precio pactado con ese proveedor; cuando está vacío,
  la pantalla de cuenta corriente muestra el costo de referencia identificado como «(costo)».

Los valores de los productos nuevos son **datos de demostración**, no cotizaciones de mercado.

## 1. Productos SEMILLA existentes (cargados el 22/11/2026)

Fuente original: script `Temp/opencode/seed_data.mjs` (fuera del repositorio). Cada producto se
creó con `POST /api/Productos` y su apertura se cargó con `POST /api/Stock/ingreso`.

| Código | Producto | Apertura (manual) | Unidades por compras | Existencia actual |
|---|---|---:|---:|---:|
| SEMILLA-001 | Coca Cola 500ml | 24 | 0 | 24 |
| SEMILLA-002 | Agua Villavicencio 500ml | 18 | 0 | 18 |
| SEMILLA-003 | Papitas Lays 45g | 15 | 0 | 15 |
| SEMILLA-004 | Alfajor Havanna 57g | 20 | 0 | 20 |
| SEMILLA-005 | Chocolatina Águila 40g | 16 | 0 | 16 |
| SEMILLA-006 | Galletitas Oreo 6u | 12 | 0 | 12 |
| SEMILLA-007 | Yerba Mate Playadito 500g | 10 | 0 | 10 |
| SEMILLA-008 | Café La Virginia 250g | **8** | **2** (compras 6 y 7) | 10 |
| SEMILLA-009 | Lavandina 1L | **14** | **2** (compra 6) | 16 |
| SEMILLA-010 | Pañuelos Higiénicos x10 | 12 | 0 | 12 |
| **Total** | | **149 manuales** | **4 compradas** | **153** |

Las compras 6 y 7 son operaciones históricas reales; **no se modifican**. Las 149 unidades
manuales son la apertura documentada y **no se alteran**.

## 2. Productos nuevos (`scripts/seed-kiosco.mjs`)

Cada producto se crea con su proveedor y precio de compra, y su apertura se carga con
`POST /api/Stock/ingreso`. El script es idempotente: si el código ya existe, **no escribe**.

| Código | Apertura (unidades) |
|---|---:|
| KIO-BEB-011 Pepsi 500ml | 24 |
| KIO-BEB-012 Sprite 500ml | 18 |
| KIO-BEB-013 Agua Villa del Sur 600ml | 30 |
| KIO-BEB-014 Jugo Baggio Naranja 1L | 24 |
| KIO-LAC-015 Leche La Serenísima 1L | 20 |
| KIO-GOL-021 Chocolinas 118g | 20 |
| KIO-GOL-022 Galletitas Bagley Surtidas | 15 |
| KIO-GOL-023 Chocolate Milka 90g | 15 |
| KIO-GOL-024 Gomitas Mogul 500g | 14 |
| KIO-SNK-031 Palitos Salados Arcor 100g | 18 |
| KIO-SNK-032 Maní La Pehuén 200g | 12 |
| KIO-YER-041 Yerba Taragüi 500g | 12 |
| KIO-CAF-042 Café Cabrales Molido 250g | 10 |
| KIO-LIM-051 Detergente Magistral 750ml | 12 |
| KIO-ALM-061 Papel Higienol 4u | 16 |
| **Total apertura nueva** | **260** |

Existencia total de productos comerciales después de la normalización: **153 + 260 = 413 unidades**,
de las cuales **409 son apertura manual** y **4 están explicadas por compras reales**.

## 3. Reglas para futuras semillas

1.Usar siempre la API real: mismos endpoints, validadores y permisos que una alta manual.
2. Verificar el código antes de crear (`GET /api/Productos/buscar?codigo=…`); si existe, informar
   diferencias y **no sobrescribir**.
3. Crear el producto con `ProveedorPrecios` informado (precio de compra válido o explícitamente vacío).
4. Cargar la apertura con `POST /api/Stock/ingreso`; **nunca** inventar una compra para justificar stock.
5. No borrar ni modificar compras, ventas, pagos, aplicaciones ni movimientos de caja existentes.
