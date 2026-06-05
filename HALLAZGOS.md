# HALLAZGOS — EDWIN-AVELAR
## Parte 0 — Conozco el sistema
- Flujo de `POST /api/pedidos`:
1) El cliente envia la peticion 
2) PedidosController recibe la solicitud y el metodo PedidoService.CrearPedido() tiene la logica a ejecutar
3) se valida que el cliente exista en la DB
4) se crea la instacia del pedido con estado en Pendiente
5) despues se valida que cada producto exita, se valida la vigencia y estado y se calcula el descuento
6) si se proporciona un cupon se busca en la base, se valida su vegencia y se  calcula el descuento
7) se calcula el impuesto y el total del pedido 
8) se realiza el cobro en la pasarela de pago
9) segun el resultado del cobro se actualiza el estado del pedido
10) se descuenta del inventario del producto 
11) se genera una linea de comprobamte del cliente
12) se almacena el pedido en la DB, mediante EF
13) se devuelve el pedido como respuesta al cliente

- Servicios y responsabilidades:
PedidosController
Responsable de recibir la solicitud HTTP y delegar el procesamiento al servicio de pedidos.

PedidoService
Es el servicio principal del proceso. Orquesta la creacion del pedido, aplica cupones, calcula descuentos, impuestos, total, realiza el cobro y coordina la persistencia.

InventarioService

Responsable de validar la existencia de inventario y descontar el stock de los productos comprados.

PasarelaPagoService

Responsable de simular el cobro del pedido y devolver el resultado de la transaccion.

TiendaDbContext

Proporciona acceso a la base de datos mediante Entity Framework Core para clientes, productos, cupones y pedidos.

- Ubicacion de la logica de negocio:
Se encuentra en PedidoService.CrearPedido() y utiliza PasarelaPagoService para ejecutar el cobro y determinar el estado final del pedido.

Logica de inventario

Se encuentra en InventarioService.DescontarStock(), donde se valida el stock disponible y se actualiza la existencia del producto.

Logica de impuestos

Se encuentra en PedidoService.CrearPedido(), especificamente en la seccion donde se calcula:
Subtotal
Descuento por cupon
Impuesto
Total final del pedido


## Parte 1 — Triage y priorización
| Orden | Ticket | Severidad / Impacto | Urgencia | Contención inmediata | Escalo a |
|-------|--------|---------------------|----------|----------------------|----------|
|1| TICK-206 | Crítica. Posible vulnerabilidad de seguridad e inyección de consultas. Puede comprometer información y afectar la integridad del sistema. | Alta     | Restringir temporalmente búsquedas con caracteres sospechosos y revisar logs de acceso.      | Equipo de Seguridad y Desarrollo. |
|2| TICK-205 | Crítica. Riesgo financiero, existen pedidos marcados como pagados sin evidencia de cobro.                                                 | Alta     | Suspender conciliación automática y revisar manualmente los pedidos afectados.               | Finanzas y Desarrollo.            |
|3| TICK-201 | Alta. Afecta inventario y cumplimiento de entregas, generando ventas de productos sin existencia.                                         | Alta     | Bloquear temporalmente la venta del producto afectado y monitorear inventario.               | Logística y Desarrollo.           |
|4| TICK-203 | Alta. Genera errores 500 al usuario e impide completar pedidos. Impacta la experiencia del cliente.                                       | Alta     | Identificar clientes y cupones afectados para evitar nuevas incidencias mientras se corrige. | Atención al Cliente y Desarrollo. |
|5| TICK-202 | Media-Alta. Los montos calculados no coinciden con los esperados por Finanzas. Puede generar reclamos y diferencias contables.            | Media    | Revisar manualmente pedidos con cupones hasta corregir el cálculo.                           | Finanzas y Desarrollo.            |
|6| TICK-204 | Media. El reporte funciona, pero presenta tiempos de respuesta elevados y posibles timeouts.                                              | Media    | Reducir temporalmente el rango de fechas consultado y ejecutar reportes fuera de horas pico. | Finanzas y Desarrollo.            |



## Parte 2 — Diagnóstico a partir de evidencia (25 min)

Tienes el archivo `logs-produccion.txt` y los tickets del Anexo A. **Sin corregir aún**, para **al menos cuatro** síntomas distintos escribe una hipótesis de causa raíz:

TICK-203 — Algunos pedidos generan error 500
Sospecho: PedidoService.CrearPedido() y PedidoService.GenerarLineaComprobante().
Evidencia:
Log:
System.NullReferenceException
PedidoService.CrearPedido(CrearPedidoDto dto) line 64
Log:
PedidoService.GenerarLineaComprobante(Pedido pedido)
El ticket menciona que ocurre con el cupón PROMO50 y con un cliente específico.
Hipótesis:
El cupón podría no existir en la base de datos y el código intenta acceder a sus propiedades sin validar si es nulo.
El cliente podría no tener correo registrado y se intenta ejecutar cliente.Email.ToUpper().
Reproducción:
Crear un pedido utilizando el cupón PROMO50 que no exista en la base de datos.
Crear un pedido con un cliente que tenga el campo Email en null.
Verificar si se produce un error 500.

TICK-201 — Stock negativo en inventario
Sospecho: InventarioService.DescontarStock().
Evidencia:
Log:
Producto 4 (Monitor 24") Stock resultante = -1
El ticket indica que dos pedidos se realizaron casi al mismo tiempo.
Hipótesis:
Existe una condición de carrera. Dos procesos leen el mismo stock antes de que alguno actualice el valor.
Reproducción:
Configurar un producto con stock igual a 1.
Ejecutar dos solicitudes simultáneas de compra.
Verificar si ambas se aprueban y el stock termina en negativo.

TICK-205 — Pedido marcado como pagado sin cobro exitoso
Sospecho: PedidoService.CrearPedido().
Evidencia:
Log:
Pedido 1190 marcado Pagado pero la pasarela no devolvió referencia.
En el bloque catch del proceso de cobro se modifica el estado del pedido.
Hipótesis:
Si la pasarela lanza una excepción, el sistema continúa marcando el pedido como Pagado.
Reproducción:
Simular una caída o timeout de la pasarela de pago.
Crear un pedido.
Verificar el estado final almacenado en la base de datos.

TICK-202 — Cálculo incorrecto de impuestos y cupones
Sospecho: PedidoService.CrearPedido().
Evidencia:
Finanzas reporta diferencias entre el total calculado por el sistema y sus cálculos manuales.
El ticket indica comportamientos inconsistentes con la vigencia de cupones.
Hipótesis:
El impuesto se calcula sobre el subtotal completo en lugar de aplicarse después del descuento.
La validación del cupón utiliza DateTime.Now mientras el campo almacenado utiliza UTC.
Reproducción:
Crear un pedido con el cupón BIENVENIDA10.
Comparar subtotal, descuento, impuesto y total con un cálculo manual.
Probar cupones cercanos a su fecha de expiración para validar diferencias horarias.

TICK-204 — Reporte de ventas lento
Sospecho: ReporteService.
Evidencia:
Log:
Duración: 54.812 s
Timeout reportado por Finanzas cuando aumenta el volumen de pedidos.
Hipótesis:
El reporte podría estar cargando grandes volúmenes de datos en memoria o ejecutando consultas ineficientes.
Reproducción:
Poblar la base de datos con un volumen elevado de pedidos.
Solicitar el reporte para varios meses.
Medir tiempos de respuesta y analizar consultas ejecutadas.

## Parte 3 — Corrección de defectos (lo central) (90 min)

Sobre el código, resuelve los incidentes que diagnosticaste. Hay **al menos siete defectos** de naturaleza distinta. Para cada corrección:

- Haz el cambio **mínimo y seguro** que resuelva la causa raíz (no parches que tapen el síntoma).
- Explica en `HALLAZGOS.md` el antes/después y **por qué** tu solución es correcta.
- Cuida no introducir regresiones. Si un cambio tiene efectos colaterales, decláralos.

Criterios que valoramos especialmente:
- Integridad de datos y comportamiento bajo **concurrencia**.
- **Seguridad** (entradas no confiables).
- **Corrección de la lógica de negocio** (el dinero debe cuadrar al centavo).
- **Observabilidad**: que una falla nunca quede invisible.
- **Rendimiento** sobre volúmenes reales.

## Parte 3 — Correcciones
### TICK-206 — Buscador vulnerable · commit `2659a2c`
- **Síntoma:** 
Al ingresar ciertos caracteres en el buscador de productos, la API devolvia errores o resultados inesperados.
- **Causa raíz:** `<archivo:línea>` — 
`src/MercadoVerde.Infrastructure/Data/ProductoRepository.cs` — el metodo `BuscarPorNombre()` construia una consulta SQL concatenando directamente el texto ingresado por el usuario y la ejecutaba con `FromSqlRaw()`. Esto podia provocar errores con comillas simples y abria riesgo de SQL Injection.
- **Corrección:** 
Antes se hacia una consulta SQL dinamica concatenando el parametro `termino`.  
Despues se reemplazo por una consulta LINQ usando `Where()` y `Contains()`, permitiendo que Entity Framework genere una consulta parametrizada.  
Esto elimina la concatenacion de entrada no confiable y mantiene la busqueda por nombre sin distinguir mayusculas/minusculas.
- **Regresiones / efectos colaterales:** 
La busqueda sigue funcionando para texto normal como `mouse`. El cambio puede modificar levemente el SQL generado por Entity Framework, pero reduce el riesgo de seguridad y evita errores por caracteres especiales.

### TICK-205 — Pedido marcado como pagado sin cobro exitoso · commit `636a54c`
- **Síntoma:** Pedido en estado Pagado sin referencia de pasarela.
- **Causa raíz:** `PedidoService.CrearPedido()` — si la pasarela lanzaba excepcion, el `catch` marcaba el pedido como `Pagado`.
- **Corrección:** Ahora solo se marca `Pagado` cuando la pasarela aprueba y devuelve referencia. Si falla o no hay referencia, queda `Rechazado`.
- **Regresiones / efectos colaterales:** Los pedidos con fallo de pasarela ya no descuentan dinero inexistente como pagado; podrian requerir reintento de pago.

### TICK-203 — Algunos pedidos generan error 500 · commit `7ba09a5`
- **Síntoma:** Algunos pedidos devolvian error 500 al usar `PROMO50` o con un cliente especifico.
- **Causa raíz:** `PedidoService.CrearPedido()` no validaba si el cupon existia antes de acceder a sus propiedades. Ademas, `GenerarLineaComprobante()` asumia que el cliente tenia email.
- **Corrección:** Se agrego validacion para cupon nulo y manejo seguro cuando el cliente no tiene email registrado.
- **Regresiones / efectos colaterales:** Un cupon inexistente ya no rompe el pedido; simplemente no aplica descuento. Los clientes sin email pueden generar pedido sin romper el flujo.

### TICK-202 — El cobro con cupón no cuadra · commit `639570d2`
- **Síntoma:** En pedidos con cupon valido, el impuesto y total final no coincidian con el calculo de Finanzas.
- **Causa raíz:** `PedidoService.CrearPedido()` calculaba el impuesto sobre el subtotal completo y no sobre la base con descuento. Ademas, validaba `FechaExpiracionUtc` contra `DateTime.Now`, mezclando UTC con hora local.
- **Corrección:** Se cambio la validacion de vigencia para usar `DateTime.UtcNow` y el impuesto ahora se calcula sobre `subtotal - descuento`.
- **Regresiones / efectos colaterales:** Los totales de pedidos con cupon cambiaran al monto correcto; pedidos sin cupon mantienen el comportamiento esperado.

### TICK-205 — Un pedido quedó 'Pagado' pero el dinero nunca entró · commit `<636a54cc>`
- **Síntoma:** Existian pedidos marcados como Pagado aunque no se habia completado el cobro.
- **Causa raíz:** `PedidoService.CrearPedido()` marcaba el pedido como `Pagado` cuando la pasarela lanzaba una excepción. Además, no se validaba que una aprobación incluyera una referencia valida.
- **Corrección:** Se modifico el flujo para marcar el pedido como `Rechazado` cuando la pasarela falla y solo permitir el estado `Pagado` cuando el cobro es aprobado y devuelve una referencia valida.
- **Regresiones / efectos colaterales:** Los pedidos afectados por fallas de pasarela ya no quedaran registrados como pagados, reduciendo inconsistencias financieras.

### TICK-201 — Stock negativo por concurrencia. · commit `<4d486ca>`
- **Síntoma:** Se confirmaron pedidos casi simultaneos del Monitor 24" y el stock termino en negativo.
- **Causa raíz:** `InventarioService.DescontarStock()` leia, validaba y actualizaba el stock sin proteccion contra concurrencia. Dos solicitudes podian leer el mismo stock disponible antes de que una guardara el cambio.
- **Corrección:** Se agrego una seccion critica con `lock` para que la validacion y actualizacion de inventario se ejecuten de forma exclusiva dentro de la instancia de la API.
- **Regresiones / efectos colaterales:** La solucion reduce el riesgo de stock negativo en una sola instancia de aplicacion. En un ambiente con multiples instancias, seria recomendable mover esta proteccion a nivel de base de datos mediante una actualizacion atomica o concurrencia optimista.

### TICK-204 — El reporte de ventas se cuelga · commit `<f1b1de0>`

- **Síntoma:** El reporte de ventas tardaba casi un minuto y en ocasiones expiraba.
- **Causa raíz:** `ReporteService.GenerarReporteVentas()` cargaba los pedidos en memoria y luego hacía consultas adicionales por cada pedido para obtener líneas y cliente.
- **Corrección:** Se reemplazó el recorrido manual por una proyección LINQ que calcula los datos del reporte en una sola consulta.
- **Regresiones / efectos colaterales:** El resultado funcional se mantiene, pero se reduce la cantidad de consultas y el tiempo de respuesta.

## Parte 4 — Cambio de requerimiento
Negocio solicita una mejora pequeña pero real:

> *"Queremos un tope: ningún cupón puede generar un descuento mayor a **$15.00** en un pedido, sin importar el porcentaje. Si el descuento calculado lo supera, se aplica $15.00 y se deja constancia."*

La regla se implemento en `PedidoService.CrearPedido()`, en la misma seccion donde se valida y aplica el cupon. Elegi esta ubicacion porque ahi ya existe el contexto necesario: subtotal, cupon activo, porcentaje de descuento y calculo del total.

Se agrego un tope maximo de descuento de $15.00. Si el porcentaje del cupon genera un descuento mayor, el sistema aplica unicamente $15.00.

Para dejar constancia util para soporte, agregue un comentario en el punto exacto donde se limita el descuento. En un sistema productivo, lo ideal seria registrar este evento en logs o guardar una observacion del pedido indicando que el descuento fue limitado por regla de negocio.

Para probarlo, usaria un pedido con subtotal alto y un cupon de alto porcentaje. Por ejemplo, un pedido de $200.00 con un cupon del 20% deberia calcular inicialmente $40.00 de descuento, pero el descuento aplicado final debe quedar en $15.00.


## Parte 5 — Comunicación y cierre (gestión)
Incidente seleccionado: TICK-202 — El cobro con cupón no cuadra

Causa:
La fecha de expiración de los cupones se almacenaba en UTC (FechaExpiracionUtc), pero durante la validación se comparaba contra DateTime.Now, que utiliza la hora local del servidor. Esto generaba comportamientos inconsistentes dependiendo de la zona horaria y la hora en que se ejecutaba la validación.

Impacto:
Algunos cupones podían ser considerados vigentes cuando ya habían expirado o, por el contrario, ser rechazados antes de tiempo. Esto provocaba diferencias en los descuentos aplicados y en el cálculo final de los pedidos.

Corrección aplicada:
Se modificó la validación para utilizar DateTime.UtcNow, manteniendo consistencia entre la fecha almacenada y la fecha utilizada para la comparación. Adicionalmente, se corrigió el cálculo del impuesto para que se aplique sobre la base imponible después del descuento.

Acción preventiva:
Definir como estándar del proyecto el uso de UTC para almacenamiento y validación de fechas. Además, incorporar pruebas automatizadas para escenarios cercanos a la fecha de expiración de cupones y documentar el manejo de zonas horarias dentro de las reglas de negocio.

Mensaje para el área de negocio

Identificamos una inconsistencia en la validación de cupones relacionada con el manejo de fechas y horarios. Esto podía ocasionar que algunos cupones fueran aceptados o rechazados incorrectamente cerca de su fecha de vencimiento. Se realizó una corrección para que todas las validaciones utilicen el mismo estándar de tiempo y se ajustó el cálculo asociado a los descuentos. A partir de ahora los cupones se comportarán de forma consistente independientemente de la hora o ubicación del servidor.