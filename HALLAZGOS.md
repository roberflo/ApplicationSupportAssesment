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

| Orden | Ticket | Área | Severidad / Impacto | Urgencia | Contención inmediata | Escalo a |
|-------|--------|------|---------------------|----------|----------------------|----------|
| 1 | TICK-205 | Backend | Crítica. Pedido quedó Pagado pero el dinero nunca entró. Sin referencia de pasarela. Riesgo financiero. | Alta. Puede seguir marcando cobros inexistentes en cada venta. | Pausar confirmaciones manuales. Auditar pedidos Pagado sin referencia de pasarela. | Finanzas |
| 2 | TICK-206 | Backend | Crítica. Buscador API devuelve resultados extraños o errores con ciertos caracteres. Seguridad pide prioridad. | Alta. Endpoint expuesto y activo. | Monitorear logs. Limitar búsquedas con caracteres especiales. Avisar a agentes. | Seguridad |
| 3 | TICK-301 | Frontend | Crítica. Buscador del panel con comportamiento inesperado en ciertos nombres o términos. Seguridad pide prioridad. | Alta. Afecta panel de agentes en producción. | Evitar búsquedas con términos sospechosos hasta corrección. Avisar al equipo de atención. | Seguridad |
| 4 | TICK-201 | Backend | Alta. Dos pedidos simultáneos dejaron stock en -1. Afecta cumplimiento de entregas. | Alta. Ocurre en campañas con tráfico alto. | Alertar Logística. Evaluar bloqueo temporal del producto afectado. | Logística |
| 5 | TICK-303 | Frontend | Alta. Doble clic en Confirmar y cobrar pedido genera dos pedidos. | Alta. Frecuente cuando el botón tarda. | Instructivo de un clic y esperar. Revisar pedidos duplicados del día. | Logística |
| 6 | TICK-203 | Backend | Alta. Algunos pedidos fallan con error 500. Ocurre con un cliente en particular y cupón PROMO50. | Media-alta. Intermitente pero detiene ventas. | Identificar cliente y cupón afectados. Workaround sin PROMO50. | Atención al cliente |
| 7 | TICK-305 | Frontend | Alta. Si el backend falla, el panel muestra que la operación salió bien. El agente no ve el error. | Media-alta. Riesgo de creer que el pedido se confirmó cuando no. | Instructivo de verificar pedido en API o Swagger antes de dar por cerrada la venta. | Atención al cliente |
| 8 | TICK-202 | Backend | Media-alta. Con BIENVENIDA10 el impuesto sale más caro y el total no cuadra con Finanzas. La vigencia de cupones varía según la hora del día. | Media. Afecta contabilidad. No detiene todas las ventas. | Validar manualmente pedidos con BIENVENIDA10. Documentar discrepancias de totales e impuestos. | Finanzas |
| 9 | TICK-302 | Frontend | Media-alta. Subtotales con muchos decimales y sin símbolo de moneda. Total estimado del panel no coincide con lo que cobra la API. | Media. Panel no confiable para confirmar montos con el cliente. | Confirmar total vía API o Swagger antes de cerrar con el cliente. | Finanzas |
| 10 | TICK-309 | Frontend | Media. Se pueden confirmar pedidos con cantidad 0 o negativa. | Media. Genera pedidos inválidos en el sistema. | Capacitar agentes para no confirmar con cantidad menor o igual a 0. | Atención al cliente |
| 11 | TICK-306 | Frontend | Media. Reporte no incluye pedidos del último día del rango seleccionado. | Media. Reportes incompletos para Finanzas. | Workaround de usar fecha hasta el día siguiente. | Finanzas |
| 12 | TICK-204 | Backend | Media. Reporte de ventas tarda casi un minuto y a veces expira. Empeoró con más volumen. | Media-baja. No bloquea ventas en tiempo real. | Usar rangos de fechas más cortos. Ejecutar fuera de hora pico. | Finanzas |
| 13 | TICK-304 | Frontend | Media. Reporte de ventas congela el navegador con muchos registros. | Media-baja. Afecta productividad del equipo. | Rangos cortos. Evitar reportes masivos en hora pico. | Finanzas |
| 14 | TICK-307 | Frontend | Baja-media. Al escribir rápido aparecen resultados que no corresponden al texto actual. Se siente lento. | Baja. Problema de UX y consultas redundantes a la API. | Pedir a agentes pausar al teclear. Refrescar si no coincide. | Soporte |
| 15 | TICK-308 | Frontend | Baja. Badge de stock en verde aunque queden muy pocas unidades. | Baja. Expectativas incorrectas. No bloquea el sistema. | Verificar stock real antes de prometer entrega. | Logística |

## Parte 2 - Hipótesis de causa raíz

### TICK-205 - Un pedido quedó 'Pagado' pero el dinero nunca entró.

- **Sospecho:** `PedidoService.CrearPedido` (bloque `catch`, líneas 86-90). El usuario ve un pedido Pagado sin cobro confirmado. En código, si la pasarela lanza excepción, el `catch` igual asigna `Estado = Pagado` en lugar de rechazar o dejar pendiente.
- **Evidencia:** Log `Pedido 1190 marcado Pagado pero la pasarela no devolvió referencia`. No aparece la línea `Cobro aprobado ref=...` que sí tiene el pedido 1041 exitoso. `FixesEsperadosTests.TICK205` documenta el mismo bug.
- **Reproducción:** Repetir `POST /api/pedidos` en Swagger hasta que `PasarelaPagoService` lance `TimeoutException`. Verificar que el pedido queda `Pagado` sin log de cobro aprobado.

### TICK-206 - El buscador hace cosas raras.

- **Sospecho:** `ProductoRepository.BuscarPorNombre` (línea 23). El usuario ve resultados incorrectos o error al buscar con ciertos caracteres. En código, el término se concatena directo en SQL con `FromSqlRaw` sin parametrizar.
- **Evidencia:** Ticket Anexo A, Seguridad pide prioridad. `FixesEsperadosTests.TICK206` confirma que `x'` rompe la consulta y `' OR 1=1 --` devuelve todo el catálogo.
- **Reproducción:** `GET /api/productos/buscar?termino=x'` y `GET /api/productos/buscar?termino=' OR 1=1 --`. Comparar con `termino=mouse`.

### TICK-301 - El buscador del panel muestra comportamiento inesperado con ciertos nombres de producto o términos de búsqueda.

- **Sospecho:** `buscador-productos.tsx`, `dangerouslySetInnerHTML` en el término buscado (líneas 77-79) y en `p.Nombre` (línea 91). El agente ve HTML o scripts ejecutados en pantalla. En código, React interpreta el input o el nombre del producto como HTML en lugar de texto escapado.
- **Evidencia:** Ticket Anexo B, Seguridad pide prioridad. Mismo patrón de riesgo que TICK-206 pero en la capa de presentación del panel.
- **Reproducción:** En `http://localhost:3000`, buscar `<img src=x onerror=alert(1)>` o un producto cuyo nombre contenga HTML. Verificar si se ejecuta script en el navegador.

### TICK-201 - Vendimos algo que no teníamos.

- **Sospecho:** `InventarioService.DescontarStock` (líneas 19-29). Logística ve stock negativo y ventas de unidades que no existían. En código, el método hace leer, validar y escribir sin transacción atómica ni uso de `RowVersion` (declarado en `Producto` pero no usado, línea 11 de `Models.cs`).
- **Evidencia:** Log 11:48:13, dos POST del producto 4 a 9 ms de diferencia. `WARN Stock resultante = -1`. Seed del Monitor con stock inicial 2.
- **Reproducción:** Dos `POST /api/pedidos` concurrentes con `{ "productoId": 4, "cantidad": 1 }`. Revisar stock final del producto 4.

### TICK-303 - Se generan pedidos duplicados.

- **Sospecho:** `crear-pedido-form.tsx`, función `enviar` (líneas 69-81) y botón (línea 190). El agente ve dos pedidos iguales al hacer doble clic. En código existe el estado `enviando` pero el botón no tiene `disabled={enviando}` ni guard al inicio de `enviar`. Un segundo clic dispara otro POST antes del re-render.
- **Evidencia:** Ticket Anexo B, ocurre al hacer doble clic en Confirmar y cobrar pedido cuando el botón tarda.
- **Reproducción:** En el panel, armar un pedido y hacer doble clic rápido en Confirmar y cobrar pedido. Verificar dos pedidos creados en la respuesta o en la API.

## Parte 3 — Correcciones

### TICK-205 - Un pedido quedó Pagado pero el dinero nunca entró · commit `2c85744`
- **Síntoma:** Conciliación encontró el pedido 1190 en estado Pagado sin referencia de pasarela. En el log no aparece la línea Cobro aprobado ref que sí tiene el pedido 1041 exitoso.
- **Causa raíz:** `PedidoService.cs:86-90` el bloque catch asignaba Estado Pagado cuando la pasarela lanzaba excepción por timeout aunque el cobro no se completó.
- **Corrección:** Se reemplazó la asignación Pagado en el catch por Pendiente cuando la pasarela no responde. El descuento de stock y la generación del comprobante solo ocurren cuando Estado es Pagado, es decir cuando el cobro fue aprobado.
- **Regresiones / efectos colaterales:** Los intentos con pasarela caída quedarán Pendiente en lugar de Pagado ficticio. El stock ya no baja en esos casos. Comportamiento esperado para Finanzas y Logística.

### TICK-206 - El buscador hace cosas raras · commit `a8c2fa7`
- **Síntoma:** Al buscar con comillas o payloads como `' OR 1=1 --` la API devolvía resultados incorrectos o lanzaba error. Seguridad reportó inyección SQL en el catálogo.
- **Causa raíz:** `ProductoRepository.cs:23` el término del usuario se concatenaba directo en `FromSqlRaw` sin parametrizar.
- **Corrección:** Se reemplazó la consulta raw por LINQ con `Contains` sobre EF Core, que parametriza el término y mantiene la búsqueda sin distinguir mayúsculas.
- **Regresiones / efectos colaterales:** Búsquedas normales como mouse siguen funcionando. Términos maliciosos ya no pueden alterar la consulta ni devolver el catálogo completo.

### TICK-203 - Algunos pedidos truenan con error 500 · commit `3fdaf84`
- **Síntoma:** POST /api/pedidos devolvía 500 con cupón PROMO50 inexistente o con el cliente 2 sin email registrado.
- **Causa raíz:** `PedidoService.cs:62` accedía a propiedades del cupón sin validar null. `PedidoService.cs:110` llamaba ToUpper sobre Email nulo en GenerarLineaComprobante.
- **Corrección:** Se valida que el cupón exista antes de aplicar descuento. Si no existe se ignora con descuento 0. En el comprobante se usa un texto alternativo cuando el cliente no tiene email.
- **Regresiones / efectos colaterales:** Cupones inválidos ya no detienen la venta. Comprobantes de clientes sin email muestran (sin email) en lugar de fallar.

### TICK-202 - El cobro con cupón no cuadra · commit `fe40689`
- **Síntoma:** Con BIENVENIDA10 el impuesto salía más alto que en la hoja de Finanzas y el total no cuadraba. La vigencia del cupón variaba según la hora del día.
- **Causa raíz:** `PedidoService.cs:69` calculaba el IVA sobre el subtotal sin restar el descuento. `PedidoService.cs:62` comparaba FechaExpiracionUtc con DateTime.Now en lugar de DateTime.UtcNow.
- **Corrección:** El impuesto se calcula sobre subtotal menos descuento. La vigencia del cupón se valida con DateTime.UtcNow consistente con la fecha almacenada en UTC.
- **Regresiones / efectos colaterales:** Pedidos con cupón tendrán impuesto y total menores al valor incorrecto anterior. Cupones cerca de medianoche local dejan de aplicarse o rechazarse de forma inconsistente.

### TICK-201 - Vendimos algo que no teníamos · commit `3b562bc`
- **Síntoma:** Dos pedidos simultáneos del Monitor 24 dejaron el stock en -1 durante una campaña con tráfico alto.
- **Causa raíz:** `InventarioService.cs:17-29` leía, validaba y escribía el stock sin operación atómica. Dos pedidos concurrentes podían descontar sobre el mismo valor de stock en memoria.
- **Corrección:** Se añadió `IntentarDescontarStock` en `ProductoRepository` con un UPDATE atómico `Stock >= cantidad` en PostgreSQL. `InventarioService` delega el descuento al repositorio y falla si no se pudo descontar.
- **Regresiones / efectos colaterales:** Bajo concurrencia alta un pedido puede quedar Pagado y fallar al descontar stock por agotamiento, lanzando error en lugar de dejar stock negativo. Comportamiento preferible para Logística.

### TICK-204 - El reporte de ventas se cuelga · commit `eb4ec11`
- **Síntoma:** El reporte de ventas tardaba casi un minuto y a veces expiraba antes de cargar cuando creció el volumen de pedidos.
- **Causa raíz:** `ReporteService.cs:27-46` cargaba todos los pedidos del rango y luego por cada uno hacía dos consultas extra a LineasPedido y Clientes (patrón N+1).
- **Corrección:** Se reemplazó el bucle por una sola proyección LINQ en EF Core que trae PedidoId, cliente, suma de cantidades y total en una consulta SQL.
- **Regresiones / efectos colaterales:** El formato de respuesta del endpoint no cambia. Pedidos sin cliente siguen mostrando (desconocido). El tiempo de respuesta mejora de forma notable con muchos registros.

## Parte 4 — Tope de descuento
- **Dónde lo puse y por qué:** La regla vive en `PedidoService.cs` junto al cálculo del cupón, con la constante `TopeDescuentoMaximo = 15.00m`. Ahí es donde ya se conoce el subtotal y el porcentaje del cupón, así que es el punto natural para limitar el descuento antes de calcular impuesto y total. La constancia queda en `Pedido.NotaDescuento` cuando el tope aplica, con el monto calculado y el monto aplicado. Soporte puede verlo en la respuesta de POST /api/pedidos o consultando el pedido en base sin adivinar si el cupón fue recortado.
- **Cómo lo probaría:** Crear un pedido con subtotal alto y cupón de porcentaje alto, por ejemplo Monitor a 180 con un cupón del 50 por ciento. Sin tope el descuento sería 90, con tope debe quedar 15 en `Descuento` y `NotaDescuento` con el detalle. Repetir con BIENVENIDA10 sobre un producto barato, por ejemplo Mouse a 15.50, donde el 10 por ciento da 1.55 y no debe activar el tope ni llenar la nota. Correr `dotnet test` con el test `Parte4_Descuento_NoSuperaTopeDe15` para el caso límite automatizado.

## Parte 5 — Comunicación

Incidente elegido: **TICK-205** (pedido Pagado sin cobro confirmado).

### RCA (equipo técnico)

**Causa raíz:** En `PedidoService.CrearPedido`, el bloque `catch` que captura fallos de la pasarela de pago asignaba `Estado = Pagado` aunque no hubiera referencia de cobro. El flujo seguía descontando stock y generando comprobante como si la venta hubiera sido exitosa.

**Impacto:** Pedidos visibles como Pagados en el sistema sin movimiento en la pasarela. Finanzas no podía conciliar. Logística podía preparar despachos de ventas no cobradas. Riesgo financiero directo y pérdida de confianza en el estado del pedido.

**Corrección:** Se eliminó la asignación Pagado en el catch. Cuando la pasarela no responde el pedido queda Pendiente. El descuento de stock y el comprobante solo se ejecutan si el cobro fue aprobado y el estado es Pagado. Cubierto por el test automatizado `TICK205_CobroQueFalla_NoDejaPedidoPagado`.

**Acción preventiva:** En flujos de cobro externo, nunca marcar éxito en un catch genérico. Exigir evidencia explícita de aprobación (referencia de pasarela) antes de estados finales exitosos o efectos colaterales como inventario. Incluir este escenario en la suite de regresión de pedidos.

### Mensaje a negocio

Identificamos un fallo donde algunos pedidos aparecían como pagados aunque el cobro con la tarjeta no se había completado. Esto generaba diferencias entre lo que veía el sistema y lo que registraba Finanzas.

Ya corregimos el comportamiento. A partir de ahora un pedido solo quedará como pagado cuando el proveedor de pagos confirme el cobro. Si el pago no se procesa, el pedido permanecerá pendiente y el inventario no se reducirá hasta que haya confirmación.

Pueden seguir operando con normalidad. Recomendamos revisar pedidos pendientes recientes por si alguno requiere reintento de cobro con el cliente. No deberían volver a aparecer ventas marcadas como pagadas sin respaldo en conciliación.

## Recursos consultados

**Documentación oficial**
- Microsoft Learn: EF Core (LINQ, ExecuteUpdate), ASP.NET Core, xUnit
- PostgreSQL: UPDATE atómico
- README y PRUEBA.md del repositorio

**Herramientas**
- Visual Studio Code (IDE), dotnet test, Swagger, Docker Compose, Git

**IA (asistente)**
- Consultas puntuales de sintaxis C# / EF Core y revisión de borradores de texto en HALLAZGOS.md
- El diagnóstico, priorización, correcciones y pruebas los realicé yo con el código, logs y tickets como fuente principal