# HALLAZGOS - Rodrigo Antonio Guzmán Angulo

## Parte 0 - Conozco el sistema (aprox. 17 minutos)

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

## Parte 1 — Triage y priorización (aprox. 25 minutos)

| Ticket | Área | Severidad e impacto | Urgencia | Contención / Mitigación | Escalamiento / Información |
|--------|------|---------------------|----------|-------------------------|----------------------------|
| TICK-205 | Backend | Crítica. Pedido quedó Pagado pero el dinero nunca entró. Sin referencia de pasarela. Riesgo financiero. | Alta. Puede seguir marcando cobros inexistentes en cada venta. | Pausar confirmaciones manuales. Auditar pedidos Pagado sin referencia de pasarela. | Finanzas |
| TICK-206 | Backend | Crítica. Buscador API devuelve resultados extraños o errores con ciertos caracteres. Seguridad pide prioridad. | Alta. Endpoint expuesto y activo. | Monitorear logs. Limitar búsquedas con caracteres especiales. Avisar a agentes. | Seguridad |
| TICK-301 | Frontend | Crítica. Buscador del panel con comportamiento inesperado en ciertos nombres o términos. Seguridad pide prioridad. | Alta. Afecta panel de agentes en producción. | Evitar búsquedas con términos sospechosos hasta corrección. Avisar al equipo de atención. | Seguridad |
| TICK-201 | Backend | Alta. Dos pedidos simultáneos dejaron stock en -1. Afecta cumplimiento de entregas. | Alta. Ocurre en campañas con tráfico alto. | Alertar Logística. Evaluar bloqueo temporal del producto afectado. | Logística |
| TICK-303 | Frontend | Alta. Doble clic en Confirmar y cobrar pedido genera dos pedidos. | Alta. Frecuente cuando el botón tarda. | Instructivo de un clic y esperar. Revisar pedidos duplicados del día. | Logística |
| TICK-203 | Backend | Alta. Algunos pedidos fallan con error 500. Ocurre con un cliente en particular y cupón PROMO50. | Media-alta. Intermitente pero detiene ventas. | Identificar cliente y cupón afectados. Workaround sin PROMO50. | Atención al cliente |
| TICK-305 | Frontend | Alta. Si el backend falla, el panel muestra que la operación salió bien. El agente no ve el error. | Media-alta. Riesgo de creer que el pedido se confirmó cuando no. | Instructivo de verificar pedido en API o Swagger antes de dar por cerrada la venta. | Atención al cliente |
| TICK-202 | Backend | Media-alta. Con BIENVENIDA10 el impuesto sale más caro y el total no cuadra con Finanzas. La vigencia de cupones varía según la hora del día. | Media. Afecta contabilidad. No detiene todas las ventas. | Validar manualmente pedidos con BIENVENIDA10. Documentar discrepancias de totales e impuestos. | Finanzas |
| TICK-302 | Frontend | Media-alta. Subtotales con muchos decimales y sin símbolo de moneda. Total estimado del panel no coincide con lo que cobra la API. | Media. Panel no confiable para confirmar montos con el cliente. | Confirmar total vía API o Swagger antes de cerrar con el cliente. | Finanzas |
| TICK-309 | Frontend | Media. Se pueden confirmar pedidos con cantidad 0 o negativa. | Media. Genera pedidos inválidos en el sistema. | Capacitar agentes para no confirmar con cantidad menor o igual a 0. | Atención al cliente |
| TICK-306 | Frontend | Media. Reporte no incluye pedidos del último día del rango seleccionado. | Media. Reportes incompletos para Finanzas. | Workaround de usar fecha hasta el día siguiente. | Finanzas |
| TICK-204 | Backend | Media. Reporte de ventas tarda casi un minuto y a veces expira. Empeoró con más volumen. | Media-baja. No bloquea ventas en tiempo real. | Usar rangos de fechas más cortos. Ejecutar fuera de hora pico. | Finanzas |
| TICK-304 | Frontend | Media. Reporte de ventas congela el navegador con muchos registros. | Media-baja. Afecta productividad del equipo. | Rangos cortos. Evitar reportes masivos en hora pico. | Finanzas |
| TICK-307 | Frontend | Baja-media. Al escribir rápido aparecen resultados que no corresponden al texto actual. Se siente lento. | Baja. Problema de UX y consultas redundantes a la API. | Pedir a agentes pausar al teclear. Refrescar si no coincide. | Soporte |
| TICK-308 | Frontend | Baja. Badge de stock en verde aunque queden muy pocas unidades. | Baja. Expectativas incorrectas. No bloquea el sistema. | Verificar stock real antes de prometer entrega. | Logística |

## Parte 2 — Hipótesis de causa raíz
### TICK-xxx — <título>
- **Sospecho:** `<archivo/método>` porque ...
- **Evidencia:** `<línea del log / dato del ticket>`
- **Reproducción:** <pasos>

## Parte 3 (y 6) — Correcciones
### TICK-xxx — <título> · commit `<hash>`
- **Síntoma:** ...
- **Causa raíz:** `<archivo:línea>` — ...
- **Corrección:** antes/después y por qué es correcta.
- **Regresiones / efectos colaterales:** ...

## Parte 4 — Tope de descuento
- Dónde lo puse y por qué: ...
- Cómo lo probaría: ...

## Parte 5 — Comunicación
- **RCA (equipo técnico):** ...
- **Mensaje a negocio:** ...