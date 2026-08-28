# HALLAZGOS - Rodrigo Antonio Guzmán Angulo

## Parte 0 - Conozco el sistema

Levante todo con Docker y me meti a Swagger y a PedidoService.cs. Va lo que alcance a entender:

**1. Flujo de POST /api/pedidos**

El controller recibe clienteId, las lineas del pedido y opcionalmente un cupon. De ahi pasa a PedidoService.CrearPedido y ahi pasa casi todo.

Primero busca al cliente. Si no existe, truena. Luego recorre cada linea: busca el producto, le pone precio y cantidad, y va armando el subtotal.

Si mandaron cupon, lo busca en la base, checa que siga activo y no haya expirado, y le saca el % de descuento al subtotal.

Despues calcula el IVA (13% del subtotal) y el total final. Con ese monto manda a cobrar a la pasarela. Si aprueba queda Pagado, si no Rechazado.

Luego baja el stock de cada producto (InventarioService), genera el texto del comprobante con el email del cliente, guarda el pedido en Postgres y lo regresa en la respuesta.

**2. Servicios que vi**

PedidosController - basicamente recibe el POST y regresa lo que salga.

PedidoService - aqui esta la logica del pedido: lineas, cupon, impuesto, cobro, comprobante y guardar.

InventarioService - revisa que haya stock y lo descuenta.

PasarelaPagoService - simula el cobro de afuera (a veces aprueba, a veces rechaza, a veces se cae).

TiendaDbContext - la base con EF, ahi estan clientes, productos, cupones, pedidos.

ProductoRepository - para buscar en el catalogo, no entra al crear pedido.

ReporteService - el reporte de ventas, aparte.

**3. Cobro, inventario e impuestos**

El cobro lo dispara PedidoService pero el codigo que habla con la pasarela esta en PasarelaPagoService.

El inventario esta en InventarioService.DescontarStock: lee el producto, si no alcanza el stock truena, si si le resta.

Los impuestos los calcula PedidoService directo, tiene una constante TasaImpuesto = 0.13 y hace subtotal * 0.13.
