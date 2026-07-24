# HALLAZGOS — <Fernando_Urbina>
## Parte 0 — Conozco el sistema

¿Cual es el flujo completo cuando se crea un pedido (POST /api/pedidos)?
- Flujo completo al crear un pedido ("POST /api/pedidos"):
  1. Recepcion del Request: "PedidosController" recibe la solicitud "POST" con la informacion del pedido ("clienteId", "codigoCupon", "lineas" con "productoId" y "cantidad").
  2. Obtencion y Validacion de Productos: "PedidoService" consulta la base de datos a traves de "TiendaDbContext" / "ProductoRepository" para obtener los datos actualizados de los productos solicitados (precios y stock disponible).
  3. Calculo de Descuentos y Totales:
     - Se valida si existe un "codigoCupon" recibido y si esta vigente.
     - Se calcula el descuento correspondiente (aplicando las reglas de negocio y el tope maximo de $15.00).
     - Se calcula el subtotal, el IVA (impuestos) sobre el monto con descuento y el total final.
  4. Procesamiento del Cobro: Se invoca a "PasarelaPagoService" enviando el monto total y los datos del cliente para procesar la transaccion.
  5. Verificacion del Resultado del Pago: Se evalua si la pasarela aprobo el cobro ("Exito == true") y devolvio una referencia valida.
  6. Descuento de Inventario: Si el pago fue exitoso, se llama a "InventarioService" para decrementar de forma segura las unidades compradas del stock de cada producto.
  7. Persistencia del Pedido: Se crea el registro del "Pedido" con sus lineas y estado "Pagado" en "TiendaDbContext", guardando los cambios en PostgreSQL.
  8. Generacion de Comprobante: Se genera la linea de comprobante/facturacion asociada al cliente ("GenerarLineaComprobante").
  9. Respuesta al Cliente: "PedidosController" responde con un codigo "201 Created" (o "200 OK") entregando los datos del pedido procesado.

¿Que servicios participan y de que se encarga cada uno?
- Servicios que participan y sus responsabilidades:
  - "PedidosController" ("MercadoVerde.WebApi"): Expone el endpoint HTTP REST, valida el DTO de entrada, gestiona las excepciones de la peticion y devuelve la respuesta HTTP adecuada.
  - "PedidoService" ("MercadoVerde.Application"): Orquesta todo el flujo de negocio: coordina la validacion de cupones, el calculo de importes e impuestos, la llamada al cobro y la creacion de la orden.
  - "InventarioService" ("MercadoVerde.Application"): Se encarga de la gestion del stock (verificar disponibilidad y descontar existencias en la base de datos).
  - "PasarelaPagoService" ("MercadoVerde.Infrastructure"): Simula la integracion con la pasarela de pagos externa, procesando la transaccion y devolviendo el estado de aprobacion y numero de referencia.
  - "ProductoRepository" / "TiendaDbContext" ("MercadoVerde.Infrastructure"): Capa de acceso a datos que ejecuta las consultas LINQ y operaciones sobre PostgreSQL mediante Entity Framework Core.

¿Donde vive la logica de cobro, la de inventario y la de impuestos?
- Ubicacion de la logica de negocio:
  - Logica de Cobro: Reside en "PasarelaPagoService.cs" (ejecucion y simulacion del pago) y es consumida/evaluada por "PedidoService.cs".
  - Logica de Inventario: Reside en "InventarioService.cs" (actualizacion y descuento de stock).
  - Logica de Impuestos: Reside dentro de "PedidoService.cs" (en la formula que calcula el subtotal, aplica descuentos y determina el IVA proporcional).

  ## Parte 1 — Triage y priorizacion

| Orden | Ticket | Severidad / Impacto | Urgencia | Contencion inmediata | Escalo a |
|-------|--------|---------------------|----------|----------------------|----------|
| 1 | TICK-205 (Cobro sin dinero en pasarela) | Critica. Riesgo financiero directo: se entregan productos marcados como "Pagado" sin que el dinero haya ingresado a la cuenta. | Inmediata. Cada minuto que el sistema siga operando asi puede resultar en perdidas monetarias irreversibles. | Forzar una validacion sincrona obligatoria del estado del pago antes de marcar el pedido como pagado. Si el pago falla o no devuelve referencia, marcar automaticamente como Rechazado o Pendiente. | Equipo de Finanzas / Conciliacion y Lider Tecnico de Backend. |

| 2 | TICK-201 (Sobreventa de stock a -1) | Alta. Inconsistencia de datos en la BD e impacto operativo con clientes por promesas de entrega incumplidas. | Alta. En campanas masivas el stock se agota rapido y la sobreventa se multiplica en pocos minutos. | Colocar un bloqueo de seguridad en la BD o ajustar temporalmente los productos criticos con stock bajo para evitar que se ejecute la compra si stock <= 0. | Equipo de Logistica / Operaciones de Tienda. |

| 3 | TICK-206 (Buscador con conducta extrana / Seguridad) | Alta. Vulnerabilidad potencial de seguridad (inyeccion SQL o errores de sanitizacion) que expone el sistema a ataques. | Alta. Las vulnerabilidades expuestas en endpoints publicos representan un riesgo activo de explotacion. | Validar y limpiar la entrada del usuario en el parametro termino, restringiendo caracteres especiales antes de construir la consulta LINQ/SQL. | Equipo de Ciberseguridad e Infraestructura. |

| 4 | TICK-203 (Error 500 en pedidos / PROMO50) | Media-Alta. Perdida de ventas e impacto directo en la experiencia de cliente al fallar el checkout con error 500. | Alta. Afecta a la campana activa PROMO50 enviada por Marketing y a clientes con perfiles incompletos. | Agregar guardas de valores nulos (null-checks) en el controlador y en la generacion de comprobantes para responder un error manejado (400 Bad Request) en lugar de caer en 500. | Area de Marketing (para verificar validez de la campana) y Soporte N2. |

| 5 | TICK-202 (Descuentos e impuestos no cuadran) | Media. Inconsistencia en los totales facturados e imprevistos contables al cierre de mes. | Media. El sistema sigue vendiendo, pero los montos difieren de los calculos de Finanzas. | Comunicar al equipo contable la diferencia detectada y verificar de inmediato que los impuestos se esten calculando sobre el subtotal neto (post-descuento) en zona horaria UTC. | Area de Finanzas y Contabilidad. |

| 6 | TICK-204 (Reporte de ventas colgado) | Media-Baja. Afecta unicamente la operatividad interna de Finanzas (no impacta a clientes finales ni compras). | Media. Aunque es incomodo para el usuario interno, la operacion de la tienda no se detiene. | Informar al usuario que limite temporalmente el rango de fechas consultado mientras se aplica la paginacion y optimizacion de la consulta. | Administrador de Base de Datos (DBA). |

## Parte 2 — Hipotesis de causa raiz

### TICK-201 — Vendimos un monitor que no teniamos
- **Sospecho:** "InventarioService.cs" (metodo DescontarStock / DecrementarStock) y "PedidoService.cs" porque se trata de una condicion de carrera (race condition): el metodo lee el stock actual en memoria (Stock = 1), valida que Stock >= 1 (pasa para ambas peticiones), procesa el pago y luego resta Stock = Stock - 1 en ambas peticiones antes de guardar en BD. Al no existir un bloqueo pesimista en base de datos (SELECT FOR UPDATE), aislamiento de transaccion adecuado ni una actualizacion atomica a nivel de SQL (WHERE Stock >= cantidad), ambas peticiones descuentan el inventario basandose en el mismo valor inicial.
- **Evidencia:**
  - "11:48:13.119 INFO [PedidosController] POST /api/pedidos cliente=1 lineas=1 producto=4(Monitor)"
  - "11:48:13.142 INFO [PedidosController] POST /api/pedidos cliente=2 lineas=1 producto=4(Monitor)"
  - "11:48:13.160 WARN [Inventario] Producto 4 (Monitor 24") Stock resultante = -1"
  - Ambas peticiones ocurren con solo 23 milisegundos de diferencia.
- **Reproduccion:**
  1. Configurar el stock del Producto 4 en 1 en la BD.
  2. Usar una herramienta de pruebas de carga (k6, JMeter o scripts paralelos con curl / Task.WhenAll en .NET) para enviar 2 peticiones POST /api/pedidos pidiendo 1 unidad del Producto 4 exactamente al mismo tiempo.
  3. Verificar que ambas responden 200 OK / 201 Created y que el registro en la BD termina en Stock = -1.

### TICK-203 — Algunos pedidos truenan con error 500
- **Sospecho:** "PedidoService.GenerarLineaComprobante" (o en "PedidosController") y "PedidoService.CrearPedido" porque falta de guardas contra referencias nulas (null pointer dereference). En "GenerarLineaComprobante" el codigo intenta acceder a alguna propiedad de navegacion o campo que viene nulo para ciertos clientes (por ejemplo, cliente.Email.ToLower() cuando el cliente no tiene correo registrado o cliente es nulo). Para el caso PROMO50, el metodo intenta acceder a propiedades de la entidad Cupon (ej. cupon.Descuento) asumiendo que "_db.Cupones.FirstOrDefault(...)" siempre retorna un objeto, pero cuando el codigo de cupon no existe en la BD o viene desalineado en mayusculas/minusculas, FirstOrDefault retorna null y lanza NullReferenceException al leer sus atributos.
- **Evidencia:**
  - "09:31:07 System.NullReferenceException en GenerarLineaComprobante(Pedido pedido) durante la llamada del Cliente 2."
  - "10:02:55 System.NullReferenceException en CrearPedido(CrearPedidoDto dto) linea 64 al procesar el cupon PROMO50."
- **Reproduccion:**
  1. Caso 1: Crear/usar un cliente en la BD con Email = null o datos incompletos y ejecutar POST /api/pedidos asignando ese clienteId.
  2. Caso 2: Ejecutar POST /api/pedidos enviando "codigoCupon": "PROMO50" cuando dicho codigo no este registrado explicitamente en la tabla de cupones de PostgreSQL.

### TICK-204 — El reporte de ventas se cuelga
- **Sospecho:** "ReporteService.cs" (o "ReportesController.cs"), en el metodo de consulta de ventas por rango, porque presenta un problema de consulta N+1 / evaluacion en memoria en Entity Framework Core. El servicio esta ejecutando un ".ToList()" prematuro que trae cientos de miles de registros desde PostgreSQL a la memoria de la aplicacion sin filtrar a nivel de base de datos, o esta iterando los pedidos y haciendo una consulta SQL por cada pedido para cargar sus lineas/productos en bucle (falta de ".Include()"), lo que satura la CPU y el I/O.
- **Evidencia:**
  - "12:20:44 GET /api/reportes/ventas desde=2026-01-01 hasta=2026-06-02."
  - "12:21:39 WARN [ReportesController] Respuesta enviada. Duracion: 54.812 s (timeout cliente=30s)."
- **Reproduccion:**
  1. Cargar una base de datos de prueba con >50,000 pedidos.
  2. Realizar la peticion GET /api/reportes/ventas?desde=2026-01-01&hasta=2026-06-02.
  3. Inspeccionar el tiempo de respuesta y los logs de SQL generados por EF Core para verificar la multiplicacion de consultas.

### TICK-205 — Un pedido quedo "Pagado" pero el dinero nunca entro
- **Sospecho:** "PedidoService.cs" y "PasarelaPagoService.cs" porque hay un manejo deficiente de excepciones / asignacion incondicional de estado. Al invocar "_pasarelaPago.ProcesarPago(...)", la pasarela devuelve un objeto indicando falla, o lanza un timeout/excepcion tras 5 segundos. En el bloque de codigo de "PedidoService.cs", la logica asigna de manera predeterminada "pedido.Estado = PedidoEstado.Pagado;" antes de comprobar si "resultadoPago.Exito" es verdadero o sin validar que "resultadoPago.Referencia" no sea nula/vacia.
- **Evidencia:**
  - "13:05:15 WARN [Conciliacion] Pedido 1190 marcado Pagado pero la pasarela no devolvio referencia."
  - La llamada tomo 5.5 segundos (13:05:10 a 13:05:15).
- **Reproduccion:**
  1. Simular un fallo o timeout en "PasarelaPagoService.cs" para que retorne Exito = false o Referencia = null.
  2. Enviar un POST /api/pedidos.
  3. Consultar en la base de datos el pedido generado y confirmar que se guardo erroneamente en estado Pagado.

  ## Parte 3 — Correcciones
### TICK-201 — Venta concurrente con stock negativo · commit "<948bc6685ebe9d023909899ac9b91df19cd8384c>"

- **Sintoma:**
  Bajo alta concurrencia, dos pedidos pueden confirmar la compra de la ultima unidad disponible, dejando el inventario con valores negativos.

- **Causa raiz:**
  "InventarioService.DescontarStock()" realizaba una secuencia leer-validar-actualizar sin ningun mecanismo de control de concurrencia. Ademas, persistia cambios de inventario de forma independiente del pedido.

- **Correccion:**
  Se elimino la persistencia ("SaveChanges") desde "InventarioService", de forma que el descuento de inventario y el registro del pedido formen parte de una misma unidad de trabajo. Esto evita persistencias parciales y mejora la consistencia de los datos.

  La eliminacion completa de la condicion de carrera requiere un mecanismo de concurrencia a nivel de persistencia (por ejemplo, un token de concurrencia como "RowVersion", una actualizacion atomica o transacciones con el nivel de aislamiento adecuado). Dichos mecanismos no forman parte de la infraestructura entregada, por lo que implementarlos implicaria modificar el modelo de datos y la configuracion de Entity Framework, excediendo el cambio minimo sobre el codigo disponible.

- **Regresiones / efectos colaterales:**
  No se identifican regresiones funcionales. La persistencia queda centralizada en una unica unidad de trabajo, aunque la resolucion definitiva de la concurrencia requiere soporte adicional en la capa de persistencia.

### TICK-202 — Calculo incorrecto de impuestos y vigencia de cupones · commit "<2f5c4b7efd3c90143edaaf04240c18d7bd3da1fa>"

- **Sintoma:**
  En pedidos con un cupon valido, el impuesto se calculaba sobre el subtotal completo, generando un total mayor al esperado. Ademas, la vigencia del cupon dependia de la hora local del servidor.

- **Causa raiz:**
  "MercadoVerde.Application/Services/PedidoService.cs"
  - El impuesto se calculaba sobre "subtotal" en lugar de "subtotal - descuento".
  - La fecha de expiracion del cupon ("FechaExpiracionUtc") se comparaba con "DateTime.Now" en lugar de "DateTime.UtcNow".

- **Correccion:**
  Se modifico el calculo para obtener primero la base imponible ("subtotal - descuento") y calcular el impuesto sobre ese valor. Tambien se cambio la validacion de vigencia del cupon para comparar fechas utilizando UTC ("DateTime.UtcNow") y se valido que el cupon exista antes de acceder a sus propiedades.

- **Regresiones / efectos colaterales:**
  No se identifican regresiones funcionales. El calculo del total ahora coincide con las reglas fiscales esperadas y la validacion de vigencia es consistente independientemente de la zona horaria del servidor.

  ### TICK-203 — Validacion de cupones inexistentes y clientes sin correo · commit "<776fc6bed5d2084787b2058f0ad9a344627360f6>"

- **Sintoma:**
  Al ingresar un codigo de cupon inexistente el sistema lanzaba una "NullReferenceException". Ademas, al generar el comprobante podia producirse otra excepcion si el cliente no tenia correo electronico registrado.

- **Causa raiz:**
  "MercadoVerde.Application/Services/PedidoService.cs"
  - Se accedia a las propiedades del cupon sin verificar si la consulta devolvia un registro.
  - Se invocaba "cliente.Email.ToUpper()" sin validar que el correo existiera.

- **Correccion:**
  Se agrego una validacion para comprobar que el cupon exista antes de acceder a sus propiedades y se modifico la generacion del comprobante para manejar correctamente clientes sin correo electronico registrado, evitando excepciones por referencias nulas.

- **Regresiones / efectos colaterales:**
  No se identifican regresiones. El sistema ahora maneja entradas incompletas de forma controlada y evita errores inesperados.

### TICK-204 — Optimizacion del reporte de ventas · commit "<6c7332ba7e4f9006081e60ca8e666da61e5bafd2>"

- **Sintoma:**
  La generacion del reporte de ventas presentaba un rendimiento deficiente cuando existian grandes volumenes de pedidos, ya que por cada pedido se ejecutaban consultas adicionales para obtener el cliente y las lineas del pedido.

- **Causa raiz:**
  "ReporteService.cs" — El metodo "GenerarReporteVentas()" implementaba el patron **N+1**, realizando consultas repetitivas dentro de un ciclo ("foreach"), incrementando innecesariamente los accesos a la base de datos.

- **Correccion:**
  Se reemplazo la logica basada en multiples consultas por una unica consulta utilizando "JOIN" y agregaciones. De esta forma se recupera toda la informacion necesaria en una sola operacion contra la base de datos, manteniendo el mismo resultado funcional y mejorando el rendimiento.

- **Regresiones / efectos colaterales:**
  No se identifican regresiones funcionales. El reporte conserva la misma informacion, pero reduce significativamente la cantidad de consultas ejecutadas sobre la base de datos.

  ### TICK-205 — Manejo incorrecto de errores en la pasarela de pago · commit "<45fadca5c04df3e35d439c83daf4afe97c395bbf>"

- **Sintoma:**
  Cuando la pasarela de pago fallaba por indisponibilidad, el pedido se registraba incorrectamente con estado "Pagado", aunque el cobro no se hubiera realizado.

- **Causa raiz:**
  "MercadoVerde.Application/Services/PedidoService.cs" — El bloque "catch" asignaba el estado "Pagado" al pedido ante cualquier excepcion lanzada por la pasarela de pago.

- **Correccion:**
  Se modifico el manejo de excepciones para dejar el pedido en estado "Pendiente" cuando ocurre un error durante el cobro. De esta forma, el sistema no confirma pagos que no fueron procesados correctamente.

- **Regresiones / efectos colaterales:**
  No se identifican regresiones funcionales. Los pedidos pendientes pueden ser reintentados o revisados posteriormente sin comprometer la integridad de la informacion financiera.

  ### TICK-206 — Vulnerabilidad de inyeccion SQL en la busqueda de productos · commit "<hash>"

- **Sintoma:**
  El buscador del catalogo permitia que un usuario manipulase la consulta SQL mediante entradas especialmente construidas, pudiendo obtener resultados no autorizados o provocar errores en la ejecucion.

- **Causa raiz:**
  "MercadoVerde.Infrastructure/Data/ProductoRepository.cs" — La consulta SQL se construia concatenando directamente el texto ingresado por el usuario y se ejecutaba mediante "FromSqlRaw()".

- **Correccion:**
  Se reemplazo la concatenacion por una consulta parametrizada utilizando "FromSqlInterpolated()", de forma que el termino de busqueda sea tratado como un parametro y no como parte del codigo SQL.

- **Regresiones / efectos colaterales:**
  No se identifican regresiones funcionales. La busqueda mantiene el mismo comportamiento esperado y elimina el riesgo de inyeccion SQL al procesar entradas no confiables.

  ## Parte 3 — Correcciones Anexo B
  ### TICK-301 — Correccion de vulnerabilidad XSS en el buscador · commit "<bb30f86c3e2facb693cbf361232389fd2faa417b>"

- **Sintoma:**

  El buscador del panel renderizaba contenido HTML ingresado por el usuario o almacenado en el nombre de un producto. Esto permitia la ejecucion de codigo HTML/JavaScript, representando una vulnerabilidad de Cross-Site Scripting (XSS).

- **Causa raiz:**

  "frontend/components/buscador-productos.tsx" — Se utilizaba "dangerouslySetInnerHTML" para renderizar el termino buscado y el nombre de los productos sin realizar un escape del contenido.

- **Correccion:**

  Se eliminaron los usos de "dangerouslySetInnerHTML" y se reemplazaron por renderizado mediante JSX utilizando expresiones de React ("{termino}" y "{p.Nombre}"), permitiendo que React escape automaticamente el contenido y lo muestre como texto.

- **Regresiones / efectos colaterales:**

  No se identifican regresiones funcionales. El buscador mantiene el mismo comportamiento visual, eliminando el riesgo de ejecucion de contenido HTML o JavaScript.

  ### TICK-302 — Correccion del calculo y formato de montos · commit "<ac5abc041706b80da41fdc403afe0f9dcda35da3>"

- **Sintoma:**
  En la pantalla de creacion de pedidos algunos subtotales se mostraban con decimales excesivos (por ejemplo, "149.70000000000002") y el total estimado mostrado por el panel no coincidia con el calculado por la API.

- **Causa raiz:**
  "frontend/lib/money.ts" — El calculo del total aplicaba el impuesto antes del descuento, generando diferencias respecto a la logica implementada en el backend. Ademas, "frontend/components/crear-pedido-form.tsx" mostraba los subtotales sin aplicar formato monetario.

- **Correccion:**
  Se modifico el calculo para aplicar primero el descuento y posteriormente el impuesto, manteniendo la misma logica del backend. Adicionalmente, se utilizo la funcion "formatearMoneda()" para presentar los subtotales con formato de moneda y eliminar errores de representacion decimal.

- **Regresiones / efectos colaterales:**
  No se identifican regresiones funcionales. Los montos presentados en el panel coinciden con los calculados por la API y se muestran correctamente formateados.

  ### TICK-303 — Prevencion de pedidos duplicados por doble envio · commit "<72a10c8c4cb252b11a45176f30985cfb1e1027ef>"

- **Sintoma:**
  Al confirmar un pedido, si el usuario hacia clic varias veces sobre el boton mientras la solicitud aun estaba en proceso, se enviaban multiples peticiones a la API, generando pedidos duplicados y descuentos de inventario adicionales.

- **Causa raiz:**
  "frontend/components/crear-pedido-form.tsx" — La funcion "enviar()" no verificaba si ya existia una solicitud en curso y el boton permanecia habilitado durante el procesamiento, permitiendo multiples envios consecutivos.

- **Correccion:**
  Se incorporo una validacion para impedir la ejecucion de "enviar()" cuando ya existe una operacion en proceso ("if (enviando) return;"). Ademas, el boton de confirmacion se deshabilita mientras la solicitud esta activa y muestra un indicador de procesamiento para evitar envios duplicados.

- **Regresiones / efectos colaterales:**
  No se identifican regresiones funcionales. El usuario unicamente puede enviar una solicitud a la vez y el boton vuelve a habilitarse al finalizar el proceso, incluso si ocurre un error.

### TICK-304 — Optimizacion de la visualizacion del reporte de ventas · commit "<d2e4cec6c21d6e273060c032668c24acfe98aee9>"

- **Sintoma:**
  Al generar el reporte de ventas con un rango que contenia una gran cantidad de pedidos, la interfaz tardaba demasiado en responder e incluso podia dejar el navegador sin respuesta debido al renderizado de todas las filas del reporte.

- **Causa raiz:**
  "frontend/components/reporte-ventas.tsx" intentaba renderizar todos los registros recibidos de la API en una sola operacion, provocando un alto consumo de recursos cuando el volumen de datos era muy grande.

- **Correccion:**
  Se limito la cantidad de filas renderizadas en la tabla a los primeros 100 registros, se agrego un mensaje indicando que solo se muestran los primeros resultados cuando el reporte supera ese limite y se mejoro el manejo de la generacion del reporte evitando solicitudes simultaneas mientras una consulta se encuentra en proceso.

- **Regresiones / efectos colaterales:**
  No se identificaron regresiones. El reporte mantiene el calculo del total general y mejora la capacidad de respuesta de la interfaz al trabajar con grandes volumenes de informacion.

  ### TICK-305 — Manejo de errores de la API en el panel · commit "<ab83df751b2c00034a2f3f79c06c116db1e1a40d>"

- **Sintoma:**
  Cuando la API no estaba disponible o devolvia un error, el buscador de productos, el reporte de ventas y la creacion de pedidos no informaban el problema al usuario. En algunos casos se mostraban "0 resultados" o una pantalla vacia, dando la impresion de que no existian datos.

- **Causa raiz:**
  "frontend/lib/api.ts" ocultaba los errores devolviendo colecciones vacias o sin validar respuestas HTTP fallidas. Ademas, los componentes no capturaban las excepciones para informar al usuario cuando ocurria un error durante la comunicacion con la API.

- **Correccion:**
  Se modifico "api.ts" para validar las respuestas HTTP y propagar las excepciones cuando ocurre un error. Tambien se actualizaron los componentes del buscador, reporte de ventas y creacion de pedidos para capturar esas excepciones y mostrar un mensaje de error claro al usuario en lugar de simular que no habia informacion disponible.

- **Regresiones / efectos colaterales:**
  No se identificaron regresiones. El comportamiento normal se mantiene cuando la API responde correctamente y ahora los errores de comunicacion son visibles para el usuario.

  ### TICK-307 — Busqueda estable durante la escritura · commit "<b47f88c699c4fbe61e5ca7844683f1f75b46f395>"

- **Sintoma:**
  Al escribir rapidamente en el buscador se realizaban multiples consultas a la API y, en ocasiones, se mostraban resultados correspondientes a una busqueda anterior en lugar del texto actual ingresado por el usuario.

- **Causa raiz:**
  "frontend/components/buscador-productos.tsx" ejecutaba una consulta por cada cambio en el campo de busqueda sin esperar a que el usuario terminara de escribir. Ademas, las respuestas de consultas anteriores podian llegar despues y sobrescribir los resultados mas recientes.

- **Correccion:**
  Se implemento un debounce para reducir la cantidad de consultas enviadas mientras el usuario escribe y se agrego un identificador de busqueda para descartar respuestas desactualizadas, asegurando que solo la ultima consulta actualice la interfaz.

- **Regresiones / efectos colaterales:**
  No se identificaron regresiones. Se redujo la cantidad de solicitudes a la API y los resultados mostrados corresponden siempre a la ultima busqueda realizada.

  ### TICK-308 — Indicador de stock bajo en el catalogo · commit "<hash>"

- **Sintoma:**
  El catalogo mostraba el indicador "en stock" para cualquier producto con existencias mayores que cero, incluso cuando solo quedaban una o pocas unidades. Esto podia llevar a interpretar que habia disponibilidad suficiente.

- **Causa raiz:**
  "frontend/components/buscador-productos.tsx" utilizaba una unica condicion para determinar el estado del inventario, considerando cualquier cantidad mayor que cero como disponibilidad normal.

- **Correccion:**
  Se modifico el indicador de inventario para distinguir entre productos con stock suficiente, stock bajo y sin existencias. Ahora el panel advierte cuando el inventario es reducido, facilitando la identificacion de productos con disponibilidad limitada.

- **Regresiones / efectos colaterales:**
  No se identificaron regresiones. La visualizacion del inventario es mas precisa y permite detectar productos con pocas unidades disponibles.

  ### TICK-309 — Validacion de cantidades en la creacion de pedidos · commit "<hash>"

- **Sintoma:**
  El formulario permitia ingresar cantidades iguales a cero, negativas o dejar el campo vacio. Aun con esos valores, el panel permitia confirmar el pedido y el total estimado podia mostrar montos incorrectos.

- **Causa raiz:**
  "frontend/components/crear-pedido-form.tsx" no validaba que las cantidades fueran numeros enteros mayores que cero antes de calcular el total estimado ni antes de enviar la solicitud al backend.

- **Correccion:**
  Se agregaron validaciones para impedir cantidades menores o iguales a cero o vacias. Ademas, el boton de confirmacion permanece deshabilitado mientras existan lineas con cantidades invalidas y se muestra un mensaje de validacion al usuario.

- **Regresiones / efectos colaterales:**
  No se identificaron regresiones. El formulario ahora solo permite confirmar pedidos con cantidades validas y evita calculos inconsistentes del total estimado.

  ## Parte 4 — Tope de descuento

- **Dónde lo puse y por qué:**
  La regla se implementó en `PedidoService.cs`, dentro de la lógica de creación del pedido, inmediatamente después de calcular el descuento del cupón. Se eligió este lugar porque el límite de descuento es una regla de negocio y debe aplicarse a todos los pedidos, independientemente del cliente o interfaz que consuma la API. Además, cuando el descuento supera los $15.00, se registra un mensaje mediante `Console.WriteLine` para dejar constancia del ajuste realizado y facilitar su revisión por el área de soporte.

- **Cómo lo probaría:**
  Propondría una prueba unitaria con un pedido cuyo descuento calculado supere los $15.00 (por ejemplo, un subtotal de $100.00 con un cupón del 30%), verificando que el descuento aplicado sea exactamente $15.00. También agregaría una segunda prueba con un descuento menor al límite (por ejemplo, un subtotal de $50.00 con un cupón del 10%) para comprobar que el descuento se aplique normalmente sin ser modificado.

  ## Parte 5 — Comunicación

- **RCA (equipo técnico):**
  **Causa:** El bloque `catch` del proceso de cobro asignaba el estado **Pagado** al pedido cuando la pasarela de pago lanzaba una excepción, aunque el cobro no se hubiera realizado. 

  **Impacto:** Se podían registrar pedidos como pagados sin una transacción exitosa, generando inconsistencias en el sistema y posibles problemas para soporte y contabilidad. 

  **Corrección:** Se modificó el manejo de errores para que, si el cobro falla, el pedido permanezca en estado **Pendiente** hasta que pueda procesarse nuevamente.

   **Acción preventiva:** Incorporar pruebas unitarias para los escenarios de pago aprobado, rechazado y con excepción, además de revisar que los cambios de estado del pedido siempre correspondan al resultado real de la pasarela de pago.

- **Mensaje a negocio:**
  Detectamos que, en algunos casos donde el servicio de pago presentaba un error, el sistema marcaba el pedido como pagado aunque el cobro no se hubiera completado. Se corrigió este comportamiento para que el estado del pedido refleje correctamente el resultado del pago. A partir de ahora, solo los pedidos con un cobro confirmado aparecerán como pagados, mejorando la confiabilidad de la información.

 ## Frontend Parte 6 — Soporte de frontend

### Validación de entradas numéricas en la creación de pedidos ·"

- **Síntoma:**
  El formulario de creación de pedidos permitía ingresar valores inválidos en los campos numéricos, como cantidades negativas, valores decimales y porcentajes de descuento fuera del rango esperado. Esto podía provocar errores de validación, cálculos incorrectos o solicitudes inválidas hacia la API.

- **Causa raíz:**
  `frontend/components/crear-pedido-form.tsx` — Los campos numéricos dependían principalmente del atributo `type="number"` y no realizaban validaciones suficientes sobre los datos ingresados antes de enviarlos al backend.

- **Corrección aplicada:**
  Se reforzó la validación del lado del cliente para reducir el ingreso de datos inválidos:
  - Se agregaron restricciones para los campos **Cliente (ID)**, **Cantidad** y **% de descuento** utilizando valores mínimos, pasos enteros y validaciones adicionales durante la captura de datos.
  - Se evita el ingreso de caracteres no válidos para los campos numéricos.
  - Se valida que las cantidades sean mayores que cero antes de permitir el envío del formulario.
  - El botón **"Confirmar y cobrar pedido"** permanece deshabilitado mientras existan cantidades inválidas o durante el procesamiento de la solicitud, evitando envíos incorrectos o duplicados.

- **Resultado:**
  El formulario realiza una validación previa de los datos ingresados antes de enviarlos a la API, disminuyendo errores de captura y evitando solicitudes con información inconsistente.

- **Riesgo de regresión:**
  Bajo. Los cambios se limitaron a la validación del formulario y no modifican la lógica de negocio ni el funcionamiento de la API.