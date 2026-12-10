export interface Rubro {
  id: number;
  nombre: string;
  descripcion?: string;
  activo: boolean;
  fechaCreacion: string;
  fechaModificacion?: string;
}

export interface Producto {
  id: number;
  nombre: string;
  descripcion?: string;
  codigo: string;
  rubroId: number;
  rubroNombre: string;
  precioVenta: number;
  costo: number;
  stockActual: number;
  stockMinimo: number;
  // Relación N:M producto ↔ proveedor (tabla "ProductoProveedor") con el
  // precio de compra pactado. precioCompra null = sin precio cargado.
  proveedorPrecios?: ProveedorPrecio[];
  activo: boolean;
  fechaCreacion: string;
  fechaModificacion?: string;
}

export interface ProveedorPrecio {
  proveedorId: number;
  precioCompra: number | null;
}

export interface Proveedor {
  id: number;
  razonSocial: string;
  cuit?: string;
  telefono?: string;
  email?: string;
  direccion?: string;
  activo: boolean;
  fechaCreacion: string;
  /** Deuda confirmada (compras bajo seguimiento). Calculado, no almacenado. */
  saldoPendiente: number;
  /** Ver CuentaCorrienteEstados del backend. */
  estadoCuenta: string;
  /** Última compra registrada; null = sin compras. */
  fechaUltimaCompra?: string | null;
}

export interface PagoAplicacion {
  ingresoMercaderiaId: number;
  monto: number;
  fecha: string;
  /** La compra destino fue anulada: no computa en saldo ni en crédito. */
  compraAnulada?: boolean;
}

export interface PagoProveedor {
  id: number;
  fecha: string;
  proveedorId: number;
  monto: number;
  montoAplicado: number;
  montoSinAplicar: number;
  estado: string;
  /** 0 = Sistema (con egreso de caja), 1 = Histórico (sin caja). */
  origen: number;
  referencia?: string | null;
  observaciones?: string | null;
  usuarioNombre: string;
  aplicaciones: PagoAplicacion[];
  /** Pago revertido: conservado como historial, fuera de los saldos. */
  revertida: boolean;
  fechaReversion?: string | null;
  motivoReversion?: string | null;
}

export interface CompraCuentaCorriente {
  id: number;
  fecha: string;
  total: number;
  /** null = sin información de pago (histórica no conciliada). */
  pagado: number | null;
  /** null = sin información de pago (histórica no conciliada). */
  saldo: number | null;
  estado: string;
  historica: boolean;
}

export interface CuentaCorriente {
  proveedorId: number;
  proveedorNombre: string;
  totalComprasSeguimiento: number;
  pagadoAplicadoSeguimiento: number;
  saldoConfirmado: number;
  historicoNoConciliado: number;
  historicoSaldoRestante: number;
  creditoSinAplicar: number;
  /** null = seguimiento sin activar (modo conservador). */
  fechaInicioSeguimiento: string | null;
  compras: CompraCuentaCorriente[];
  pagos: PagoProveedor[];
}

export interface Stock {
  id: number;
  productoId: number;
  productoNombre: string;
  productoCodigo: string;
  cantidad: number;
  stockMinimo: number;
  stockBajo: boolean;
}

/** Fila del historial de movimientos de stock. */
export interface MovimientoStock {
  id: number;
  productoId: number;
  productoNombre: string;
  /** "Ingreso" suma; "Egreso" resta. */
  tipoMovimiento: string;
  cantidad: number;
  fecha: string;
  /** "Apertura", "Compra", "Venta", "AnulacionCompra", "AnulacionVenta", "Ajuste". */
  origen: string;
  /** Id del registro de origen (venta, compra…); null si no aplica. */
  origenId: number | null;
  usuarioNombre?: string | null;
}

export interface DetalleIngresoMercaderia {
  id?: number;
  productoId: number;
  productoNombre?: string;
  cantidad: number;
  costoUnitario: number;
}

export interface IngresoMercaderia {
  id: number;
  fecha: string;
  proveedorId: number;
  proveedorNombre: string;
  observaciones?: string;
  detalles: DetalleIngresoMercaderia[];
  /** Compra anulada: se conserva el registro pero no computa en la deuda. */
  anulada: boolean;
  fechaAnulacion?: string | null;
  motivoAnulacion?: string | null;
}

export interface DetalleVenta {
  id?: number;
  productoId: number;
  productoNombre?: string;
  cantidad: number;
  precioUnitario: number;
  subtotal: number;
}

export interface Venta {
  id: number;
  fecha: string;
  usuarioId: number;
  usuarioNombre: string;
  total: number;
  metodoPago: string;
  anulada: boolean;
  detalles: DetalleVenta[];
}

export interface MovimientoCaja {
  id: number;
  fecha: string;
  tipoMovimiento: string;
  monto: number;
  descripcion?: string | null;
  usuarioNombre: string;
}

export interface Caja {
  id: number;
  fechaApertura: string;
  fechaCierre?: string | null;
  montoInicial: number;
  montoFinal?: number | null;
  diferencia?: number | null;
  abierta: boolean;
  usuarioAperturaNombre: string;
  usuarioCierreNombre?: string | null;
  totalIngresos: number;
  totalEgresos: number;
  saldoCalculado: number;
  movimientos: MovimientoCaja[];
}

export interface VentaPorMetodo {
  metodoPago: string;
  cantidad: number;
  total: number;
}

export interface ResumenDiario {
  fecha: string;
  montoInicialCaja: number;
  totalIngresos: number;
  totalEgresos: number;
  montoFinalCaja: number;
  totalVentas: number;
  costoVendido: number;
  ganancia: number;
  cantidadVentas: number;
  productosVendidos: number;
  cajaAbierta: boolean;
  usuarioApertura?: string | null;
  usuarioCierre?: string | null;
  ventasPorMetodoPago: VentaPorMetodo[];
}

export interface InformeVentas {
  desde: string;
  hasta: string;
  cantidad: number;
  totalVendido: number;
  costoVendido: number;
  ganancia: number;
  ventas: Venta[];
}

export interface InformeGanancia {
  desde: string;
  hasta: string;
  totalVendido: number;
  costoVendido: number;
  ganancia: number;
}

export interface ProductoVendido {
  productoId: number;
  productoNombre: string;
  productoCodigo: string;
  unidadesVendidas: number;
  totalVendido: number;
}

export interface Usuario {
  id: number;
  firebaseUid: string;
  email: string;
  nombre: string;
  apellido: string;
  nombreUsuario?: string;
  rolId: number;
  rolNombre?: string;
  rol?: Rol;
  activo: boolean;
  fechaCreacion: string;
}

export interface Rol {
  id: number;
  nombre: string;
  descripcion?: string;
  permisos: Permiso[];
}

export interface Permiso {
  id: number;
  nombre: string;
  descripcion?: string;
}

export interface ApiResponse<T> {
  data: T;
  success: boolean;
  message?: string;
}
