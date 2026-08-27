# HALLAZGOS - MercadoVerde

> Nota: Se esta utilizando una heramienta de inteligencia artificial para agilizar el desarrollo y resolución de la prueba tecnica, cabe mencionar que se revisa de manera muy miniciosa cada parte generada por la IA y se realizan las correcciones correspondientes.

## Parte 0 - Conozco el sistema

### 1. Flujo de `POST /api/pedidos`

1. `PedidosController` recibe el `CrearPedidoDto` desde `POST /api/pedidos` y lo entrega a `PedidoService.CrearPedido`.
2. El servicio busca al cliente. Si el ID no existe, la operación se detiene.
3. Recorre las líneas del pedido, busca cada producto y toma el precio guardado en el catálogo. Con eso arma las líneas y calcula el subtotal.
4. Si viene un cupón, busca su código y revisa si está activo y todavía está vigente.
5. Calcula descuento, impuesto y total.
6. Envía el total a la pasarela de pago y cambia el estado del pedido según la respuesta recibida.
7. Descuenta del inventario la cantidad solicitada para cada producto.
8. Genera el texto del comprobante que se enviaría al cliente.
9. Guarda el pedido y sus líneas en la base de datos con Entity Framework.
10. Devuelve el pedido y el controlador responde al cliente.

### 2. Servicios y responsabilidades

- **`PedidosController`**: recibe la petición HTTP y devuelve la respuesta del servicio.
- **`PedidoService`**: es el coordinador del caso de uso. Aquí se juntan el cálculo del pedido, el cupón, el cobro, el inventario y el guardado.
- **`InventarioService`**: se ocupa de comprobar y descontar existencias.
- **`IPasarelaPagoService`**: es el contrato con el proveedor de pagos. La implementación actual simula aprobaciones, rechazos y caídas del proveedor.
- **`ReporteService`**: arma el reporte de ventas para un rango de fechas.
- **`IProductoRepository` / `ProductoRepository`**: se encargan de consultar el catálogo.
- **`TiendaDbContext`**: es la puerta de entrada de Entity Framework a productos, clientes, cupones, pedidos y líneas.
- **`Domain`**: contiene las entidades del negocio y los estados posibles de un pedido.

### 3. Ubicación de las reglas principales

- **Cobro**: se inicia en `PedidoService` mediante `IPasarelaPagoService`; la implementación concreta está en Infrastructure/Payments.
- **Inventario**: lo maneja `InventarioService`, llamado desde `PedidoService`.
- **Impuestos**: se calculan en `PedidoService` con una tasa fija del 13%.
- **Descuentos y cupones**: también están concentrados actualmente en `PedidoService`.
- **Persistencia**: se realiza mediante `TiendaDbContext` y las abstracciones de Application.

## Parte 1 - Triage y priorización

## Anexo A - Priorización del backend

Para ordenar la bandeja, primero puse los problemas que pueden causar una pérdida de dinero, comprometer la seguridad o dejar datos de inventario incorrectos. Después vienen los errores que bloquean pedidos y, por último, el reporte lento. No esperaría a terminar un ticket para avisar: desde el primer momento involucraría al equipo dueño del proceso.

###  Orden: 1-TICK-205

Severidad: **Crítica**.

Impacto: Hay pedidos que aparecen como `Pagado` sin referencia de la pasarela. Eso deja a Finanzas sin una forma clara de confirmar si el dinero realmente entró.

Urgencia y motivo: Inmediata. Cada pedido nuevo puede aumentar la diferencia entre lo que muestra el sistema y lo que realmente cobró el proveedor.

Contención inmediata: Revisaría los pedidos afectados y pondría el flujo bajo vigilancia. Si la pasarela sigue fallando, pausaría temporalmente las confirmaciones para evitar seguir acumulando casos.

Escalo a: Finanzas/Conciliación, responsable de pagos, API y Operaciones.

### Orden: 2-TICK-201

Severidad: **Crítica-alta**.

Impacto: Dos pedidos pueden vender la misma unidad y dejar el stock negativo. Esto puede afectar las entregas y también la información que utiliza Logística.

Urgencia y motivo: Inmediata. Si hay campañas activas, el problema podría repetirse rápidamente. Si hay equipo disponible, lo trabajaría en paralelo con TICK-205.

Contención inmediata: Revisaría el inventario real, identificaría los productos afectados y limitaría temporalmente las campañas o las promesas de entrega hasta confirmar que las existencias sean correctas.

Escalo a: Logística, negocio/e-commerce, base de datos y API.

### Orden: 3-TICK-206

Severidad: **Crítica**.

Impacto: La búsqueda está construyendo SQL utilizando texto ingresado directamente por el usuario. Esto puede provocar errores con ciertos caracteres y además existe un posible riesgo de inyección SQL.

Urgencia y motivo: Inmediata. Es una entrada expuesta y considero necesario contener el problema aunque todavía no se conozca si realmente fue explotado.

Contención inmediata: Si fuera necesario, restringiría temporalmente la búsqueda, revisaría los logs y pediría apoyo al equipo de Seguridad para determinar si hubo algún intento de explotación.

Escalo a: Seguridad, infraestructura/base de datos y API.

### Orden: 4-TICK-202

Severidad: **Alta**.

Impacto: Los pedidos que utilizan cupones pueden terminar teniendo un impuesto y un total diferente al esperado. Además, la fecha de vencimiento puede comportarse de manera diferente dependiendo de la zona horaria.

Urgencia y motivo: Alta, especialmente antes de nuevas campañas o cierres financieros. También revisaría los pedidos que ya fueron creados para conocer el impacto que pudo haber tenido el problema.

Contención inmediata: Avisaría a Finanzas y Marketing. Si el negocio lo aprueba, pausaría temporalmente los cupones afectados y conservaría el detalle de los pedidos para poder conciliarlos posteriormente.

Escalo a: Finanzas, Marketing, responsable fiscal y API.

### Orden: 5-TICK-203

Severidad: **Alta**.

Impacto: Algunos pedidos están fallando con HTTP 500, lo que puede bloquear la atención al cliente. Según los logs, el problema está relacionado con un cupón inexistente y con clientes que no tienen correo.

Urgencia y motivo: Alta, pero después de contener los problemas relacionados con seguridad, pagos e inventario. Es un error visible que puede impedir completar algunas ventas.

Contención inmediata: Identificaría qué datos están provocando el error y buscaría una alternativa temporal para que Atención al Cliente pueda continuar atendiendo los casos afectados mientras se corrige el problema.

Escalo a: Atención al Cliente, Marketing, soporte de datos y API.

### Orden: 6-TICK-204

Severidad: **Media-alta**.

Impacto: El reporte tarda casi un minuto y en algunos casos expira. Esto puede impedir que Finanzas consulte la información cuando la necesita.

Urgencia y motivo: Importante, pero lo atendería después de los problemas que pueden generar pérdidas de dinero, riesgos de seguridad o información incorrecta.

Contención inmediata: Mientras se trabaja en la optimización, limitaría los rangos de fechas demasiado grandes y trataría de ejecutar las consultas más pesadas fuera de las horas de mayor tráfico.

Escalo a: Finanzas, DBA/infraestructura y API.


### Anexo A Observaciones del triage

- TICK-205 y TICK-201 pueden investigarse en paralelo si hay más de una persona disponible, porque ambos afectan la operación diaria.
- Antes de tocar datos históricos, conservaría la evidencia y acordaría con Finanzas cómo hacer la conciliación.
- Para cada ticket seguiría el mismo ciclo: reproducir el problema, encontrar la causa, aplicar el cambio mínimo, probar que no haya regresiones y dejarlo documentado.

### Anexo B - Priorización del frontend

En el panel usaría un criterio parecido al del backend, pero considerando además el impacto que tiene una acción incorrecta del agente. Primero atendería cualquier posibilidad de ejecutar código, crear pedidos duplicados o mostrar un monto equivocado. Después corregiría los errores que ocultan fallas de la API y los problemas de consistencia de la interfaz.

### Orden 1 - TICK-301: El buscador del panel ejecuta cosas

- **Severidad:** Crítica. Se está mostrando contenido ingresado por usuarios o recibido desde la API como HTML, lo que puede permitir XSS dentro del panel.
- **Urgencia:** Inmediata. Aunque sea un panel interno, puede manejar datos de clientes y pedidos. Además, el problema se puede reproducir con una entrada controlada.
- **Contención:** Dejaría de usar el renderizado HTML para el término y los nombres de productos. Mientras se publica la corrección, limitaría el acceso al panel y avisaría a Seguridad.
- **Escalo a:** Seguridad, responsable del frontend y dueño de la API.

### Orden 2 - TICK-303: Se crearon dos pedidos iguales

- **Severidad:** Crítica-alta. Un doble clic puede provocar dos cobros y dos descuentos de inventario.
- **Urgencia:** Inmediata, especialmente durante campañas o cuando la API responde lento.
- **Contención:** Deshabilitaría el botón desde el primer envío y mostraría un estado claro de procesamiento. También revisaría los pedidos duplicados creados recientemente.
- **Escalo a:** Finanzas, Logística, responsable del frontend y dueño de la API. La solución definitiva también debería considerar idempotencia en backend.

### Orden 3 - TICK-302: Los montos del panel no cuadran

- **Severidad:** Crítica-alta. El agente puede confirmar al cliente un monto distinto al que finalmente cobra la API.
- **Urgencia:** Inmediata. Afecta dinero y confianza, por lo que no lo trataría como un simple problema visual.
- **Contención:** Mostraría todos los importes con formato de moneda y advertiría que el monto confirmado por la API es la fuente final. Revisaría la diferencia entre las reglas de `money.ts` y las del backend.
- **Escalo a:** Finanzas, responsable del backend y responsable del frontend.

### Orden 4 - TICK-309: Se cuelan cantidades inválidas

- **Severidad:** Alta. Cantidades cero, negativas o vacías pueden producir pedidos inválidos y totales sin sentido.
- **Urgencia:** Alta, porque es una entrada directa al flujo de cobro y puede afectar también el inventario.
- **Contención:** Impediría confirmar si alguna cantidad no es un entero positivo, si el cliente no es válido o si no hay líneas. La validación también debe existir en backend; el frontend por sí solo no es suficiente.
- **Escalo a:** Soporte, Logística y responsable de la API.

### Orden 5 - TICK-305: Cuando la API falla, el panel no dice nada

- **Severidad:** Alta. Una falla se presenta como “0 resultados” o una pantalla vacía, y el agente puede tomar una decisión equivocada o repetir una operación.
- **Urgencia:** Alta. La falta de información complica todos los demás incidentes y dificulta saber si una acción tuvo éxito.
- **Contención:** Dejaría que el cliente HTTP propague errores y mostraría un mensaje visible, con opción de reintentar. No convertiría un error de red en una lista vacía.
- **Escalo a:** Soporte, monitoreo y responsables de API/frontend.

### Orden 6 - TICK-307: El buscador se comporta raro al escribir rápido

- **Severidad:** Media-alta. Las respuestas fuera de orden muestran información incorrecta y cada tecla genera una consulta innecesaria.
- **Urgencia:** Alta si el catálogo recibe mucho uso, aunque no tiene el mismo riesgo que un cobro o una vulnerabilidad.
- **Contención:** Agregaría debounce y cancelación o ignoraría respuestas que ya no correspondan al término actual. También evitaría lanzar otra búsqueda al presionar Enter si ya hay una en curso.
- **Escalo a:** Responsable del frontend y API, para revisar también la carga generada.

### Orden 7 - TICK-306: El reporte no incluye el último día

- **Severidad:** Media-alta. El reporte financiero queda incompleto y puede generar decisiones o conciliaciones incorrectas.
- **Urgencia:** Alta cuando se usa para cierre diario. La causa puede estar en la conversión de una fecha sin hora a un rango UTC.
- **Contención:** Revisaría el rango enviado por el navegador y usaría un límite superior exclusivo del día siguiente, con una zona horaria definida.
- **Escalo a:** Finanzas y responsables de backend/frontend, porque el defecto puede estar repartido entre ambas capas.

### Orden 8 - TICK-308: El panel dice “en stock” aunque queda poco

- **Severidad:** Media. Puede llevar a prometer existencias que no son suficientes, aunque no es una falla de seguridad ni de cobro por sí sola.
- **Urgencia:** Media-alta durante campañas o productos con inventario reducido.
- **Contención:** Cambiaría el indicador para distinguir sin stock, stock bajo y stock disponible. Confirmaría que la cantidad mostrada venga de una fuente actualizada y no de un valor fijo del frontend.
- **Escalo a:** Logística, negocio y responsable del catálogo.

### Orden 9 - TICK-304: El reporte deja el navegador pegado

- **Severidad:** Media-alta. Afecta la productividad de Finanzas y puede consumir memoria del navegador al renderizar demasiadas filas.
- **Urgencia:** Importante, pero después de corregir seguridad, dinero y duplicados.
- **Contención:** Limitaría el rango o la cantidad de filas mientras se implementan paginación, exportación o renderizado virtual. También mediría si el cuello de botella está en la API o en el navegador.
- **Escalo a:** Finanzas, frontend, backend e infraestructura.

### Resumen de atención del Anexo B

Trabajaría primero TICK-301, TICK-303, TICK-302 y TICK-309 porque pueden comprometer seguridad, dinero o inventario. Luego atendería TICK-305 y TICK-307 para recuperar la confiabilidad del panel. Finalmente resolvería TICK-306, TICK-308 y TICK-304, sin dejar de documentar si alguno de ellos requiere también un cambio en el backend.

## Parte 2 - Hipótesis de causa raíz

Para esta parte separé lo que observa el usuario de lo que probablemente está ocurriendo internamente. Las hipótesis se basan en los logs y en una primera revisión del código; antes de corregirlas las confirmaría con una reproducción controlada.

### TICK-201 - Se vendió más stock del disponible

- **Síntoma:** se confirmaron dos pedidos del Monitor 24 casi al mismo tiempo y el stock terminó en `-1`.
- **Sospecho:** `InventarioService.DescontarStock`. El método primero lee el stock, luego valida y finalmente lo descuenta. Dos solicitudes pueden leer el mismo valor disponible antes de que alguna guarde el cambio. No veo una transacción ni un control de concurrencia efectivo en este flujo.
- **Evidencia:** a las `11:48:13` se registran los pedidos `1102` y `1103` para el producto 4, y unos milisegundos después el log informa `Stock resultante = -1`.
- **Reproducción:** dejar el Monitor con stock 1 y enviar dos `POST /api/pedidos` en paralelo, usando clientes distintos. Compararía la respuesta de ambos pedidos y el stock final en la base de datos.
- **Cómo descartaría otras causas:** revisaría que el stock inicial realmente fuera 1, que cada pedido solicitara cantidad 1 y que no existiera otro proceso modificando inventario. También comprobaría si el campo `RowVersion` está configurado por EF; actualmente está declarado en la entidad, pero no se está usando en el descuento.

### TICK-202 - El impuesto y la vigencia del cupón no cuadran

- **Síntoma:** Finanzas obtiene un impuesto mayor al esperado cuando se aplica un cupón y soporte observa comportamientos distintos cerca de la fecha de expiración.
- **Sospecho:** `PedidoService.CrearPedido`. El impuesto se calcula como `subtotal * 0.13`, aunque debería calcularse sobre el subtotal después del descuento. Además, el cupón se persiste en UTC, pero se compara contra `DateTime.Now`, que usa la zona horaria local del servidor.
- **Evidencia:** el propio reporte indica que el cupón `BIENVENIDA10` no cuadra. El código muestra `decimal impuesto = subtotal * TasaImpuesto` y compara `FechaExpiracionUtc` con `DateTime.Now`. El servidor está configurado en `America/El_Salvador (UTC-6)`.
- **Reproducción:** crear un producto de $100 con un cupón de 10% y verificar que el impuesto esperado sea $11.70, no $13.00. Para la fecha, crear cupones que expiren cerca de la hora actual y probar el mismo pedido con una fecha UTC conocida, comparando el resultado con `DateTime.UtcNow`.
- **Cómo descartaría otras causas:** confirmaría que el porcentaje y la fecha almacenados en la base sean los esperados, y que el desfase no provenga del cliente que envía fechas. También compararía el total de la API con una cuenta independiente, sin usar el cálculo del frontend.

### TICK-203 - Algunos pedidos terminan en HTTP 500

- **Síntoma:** ciertos pedidos no se crean y el usuario recibe HTTP 500.
- **Sospecho:** hay al menos dos causas distintas en `PedidoService`. En el caso del cliente 2, `GenerarLineaComprobante` llama `ToUpper()` sobre `cliente.Email`, que puede ser nulo. En el caso de `PROMO50`, la búsqueda del cupón puede devolver `null` y después el código intenta leer `cupon.FechaExpiracionUtc`.
- **Evidencia:** a las `09:31:07` la excepción apunta a `GenerarLineaComprobante` para el cliente 2. A las `10:02:55` la excepción apunta a `CrearPedido` línea 64 cuando se usa `PROMO50`. El enunciado también indica que Marketing acaba de publicar ese código.
- **Reproducción:** enviar un pedido válido con `ClienteId = 2` y un producto disponible. Después enviar otro con `ClienteId = 1` y `CodigoCupon = "PROMO50"` cuando el cupón no exista en la base. Registrar el tipo de excepción y el punto donde ocurre.
- **Cómo descartaría otras causas:** verificaría primero que el cliente y el producto sí existan y que el fallo no ocurra durante el cobro o el guardado. Probaría un cupón existente y un cliente con email para separar los dos casos.

### TICK-204 - El reporte tarda demasiado

- **Síntoma:** el reporte tarda casi un minuto y supera el timeout del cliente.
- **Sospecho:** `ReporteService.GenerarReporteVentas`. Primero materializa todos los pedidos con `ToList()`. Después ejecuta una consulta para las líneas y otra para el cliente por cada pedido, lo que genera un patrón N+1 y aumenta con el volumen de datos.
- **Evidencia:** el log muestra una consulta desde enero hasta junio que tarda `54.812 s`, mientras el timeout del cliente es de 30 segundos. El código contiene explícitamente consultas dentro del `foreach`.
- **Reproducción:** ejecutar `GET /api/reportes/ventas` con un rango amplio y medir el tiempo total. En desarrollo habilitaría el logging de EF Core para contar las consultas SQL y compararía el resultado con un rango pequeño.
- **Cómo descartaría otras causas:** mediría por separado el tiempo de la base de datos, la serialización y la red. También revisaría los índices de `FechaUtc`, `PedidoId` y `ClienteId`, para no atribuir todo el problema al N+1 sin comprobar el plan de ejecución.

### TICK-205 - Pedido pagado sin referencia de la pasarela

- **Síntoma:** el pedido `1190` aparece como `Pagado`, pero no tiene referencia del proveedor de pagos.
- **Sospecho:** el `catch` de `PedidoService.CrearPedido` convierte cualquier excepción de `IPasarelaPagoService.Cobrar` en estado `Pagado`. La referencia tampoco se copia a una propiedad del pedido, por lo que el resultado del cobro no queda asociado a la venta.
- **Evidencia:** a las `13:05:15` se registra el pedido `1190` como `Pagado` y, un milisegundo después, Conciliación advierte que la pasarela no devolvió referencia. En `PasarelaPagoService`, una caída del proveedor se representa con `TimeoutException`, y el `catch` actual marca el pedido como pagado.
- **Reproducción:** usar una implementación de prueba de `IPasarelaPagoService` que lance `TimeoutException`, crear un pedido y comprobar el estado devuelto. Repetir con una respuesta rechazada y con una aprobación que sí devuelva referencia para distinguir los tres escenarios.
- **Cómo descartaría otras causas:** revisaría los logs de la pasarela y la respuesta original del proveedor para distinguir entre una aprobación sin referencia, un rechazo y un timeout. También comprobaría si el pedido se guardó antes o después del error.

### TICK-206 - La búsqueda acepta entrada peligrosa

- **Síntoma:** determinados caracteres producen errores o resultados que no corresponden con el término buscado.
- **Sospecho:** `ProductoRepository.BuscarPorNombre`. El término recibido desde la query string se concatena directamente en `FromSqlRaw`, por lo que una comilla puede romper la consulta y una expresión SQL puede cambiar su significado.
- **Evidencia:** el método construye el `LIKE` concatenando `termino.ToLower()` dentro del SQL. Esto permite que la entrada del usuario forme parte de la consulta en lugar de tratarse como un parámetro.
- **Reproducción:** probaría primero `x'` para confirmar que una comilla no rompe el endpoint. Luego probaría un texto como `' OR 1=1 --` y verificaría si devuelve productos que no contienen el término. Haría estas pruebas únicamente en un entorno controlado.
- **Cómo descartaría otras causas:** compararía el comportamiento con un término normal y revisaría la consulta generada por EF. Si el término con comilla falla incluso sin devolver resultados, sigue siendo un defecto de manejo de entrada; si el payload devuelve todo el catálogo, confirmaría además la inyección.

## Parte 3 - Corrección de defectos

### TICK-205 - Pedido pagado sin referencia de la pasarela

- **Síntoma:** un pedido podía quedar en estado `Pagado` aunque el proveedor de pagos hubiera fallado y no existiera una referencia para conciliarlo.
- **Causa raíz:** el `catch` de `PedidoService.CrearPedido` cambiaba el estado a `Pagado` ante cualquier excepción. Además, la referencia recibida de la pasarela no se guardaba en el pedido.
- **Archivo:** `src/MercadoVerde.Application/Services/PedidoService.cs` y `src/MercadoVerde.Domain/Models.cs`.
- **Corrección:** solo marco el pedido como `Pagado` cuando la respuesta está aprobada y trae una referencia no vacía. Un timeout queda como `Pendiente`, porque no se puede afirmar si el proveedor procesó o no el cobro. Los pedidos no pagados tampoco descuentan inventario. La referencia se valida en memoria y no se agrega ningún campo nuevo a la tabla `Pedidos`.
- **Verificación:** activé `TICK205_CobroQueFalla_NoDejaPedidoPagado`, usando una pasarela de prueba que lanza `TimeoutException`.
- **Posible regresión:** un pedido `Pendiente` requiere un proceso posterior de conciliación o reintento. Como siguiente paso implementaría idempotencia para evitar cobrar dos veces si se reintenta una operación cuyo resultado sea desconocido.

### TICK-201 - Se vendió más stock del disponible

- **Síntoma:** dos pedidos concurrentes podían consumir la misma unidad y dejar el inventario en negativo.
- **Causa raíz:** `InventarioService` leía el stock, lo validaba y lo guardaba en pasos separados. Entre la lectura y la actualización otra solicitud podía leer el mismo valor.
- **Archivo:** `src/MercadoVerde.Application/Services/InventarioService.cs`, `src/MercadoVerde.Application/Abstractions/ITiendaDbContext.cs` y `src/MercadoVerde.Infrastructure/Data/TiendaDbContext.cs`.
- **Corrección:** agregué una operación de descuento condicional que ejecuta un único `UPDATE`: solo modifica la fila si el producto todavía tiene al menos la cantidad solicitada. El resultado de filas afectadas indica si el descuento se pudo realizar. Así, cuando dos pedidos compiten por la última unidad, solo uno actualiza el stock y el otro recibe stock insuficiente.
- **Verificación:** probaría dos solicitudes simultáneas con stock inicial 1 y comprobaría que el stock nunca sea negativo y que solo una operación tenga éxito. La base InMemory mantiene un camino compatible para las pruebas unitarias; la protección de concurrencia efectiva corresponde al `UPDATE` atómico del proveedor relacional.
- **Posible regresión:** el pedido se cobra antes de descontar el inventario. Si el pago es aprobado pero el descuento falla por falta de stock, podría existir un cobro sin pedido confirmado. Este riesgo debe resolverse con una estrategia transaccional o de compensación e idempotencia en el flujo completo.

### TICK-206 - El buscador acepta entrada peligrosa

- **Síntoma:** una comilla podía romper la búsqueda y una entrada construida como SQL podía devolver productos que no correspondían al término escrito.
- **Causa raíz:** `ProductoRepository.BuscarPorNombre` concatenaba directamente el valor recibido desde la query string dentro de `FromSqlRaw`. La entrada del usuario podía alterar la consulta.
- **Archivo:** `src/MercadoVerde.Infrastructure/Data/ProductoRepository.cs`.
- **Corrección:** reemplacé el SQL construido manualmente por una consulta LINQ con `Where`. EF Core genera los parámetros y trata el término como texto, no como parte de la instrucción SQL. También mantuve el filtro de productos activos y la búsqueda sin distinguir mayúsculas/minúsculas.
- **Verificación:** activé el test `TICK206_Buscador_NoPermiteInyeccionNiRompeConComilla`, que comprueba tanto una comilla como el payload de inyección.
- **Posible regresión:** el comportamiento de `ToLower()` puede depender de la traducción y collation del motor de base de datos. Lo revisaría con PostgreSQL y añadiría una prueba con acentos y nombres reales del catálogo.

### TICK-202 - El impuesto y la vigencia del cupón no cuadran

- **Síntoma:** los pedidos con descuento calculaban un impuesto mayor al esperado y la vigencia de los cupones podía variar según la hora del servidor.
- **Causa raíz:** el impuesto se calculaba sobre el subtotal completo, antes de restar el descuento. Además, `FechaExpiracionUtc` se comparaba con `DateTime.Now`, aunque la fecha almacenada está en UTC.
- **Archivo:** `src/MercadoVerde.Application/Services/PedidoService.cs`.
- **Corrección:** calculé primero la base imponible como `subtotal - descuento` y apliqué sobre ella el 13% de impuesto. También cambié la comparación a `DateTime.UtcNow`, para usar la misma referencia horaria que la fecha guardada.
- **Verificación:** activé `TICK202_Impuesto_SeCalculaSobreSubtotalConDescuento`. Con un subtotal de $100 y un descuento de 10%, el impuesto queda en $11.70 y el total en $101.70.
- **Posible regresión:** todavía falta validar porcentajes fuera del rango permitido y aplicar el tope de descuento de $15.00 solicitado en la Parte 4. Esas reglas deben probarse por separado.

### TICK-203 - Algunos pedidos terminan en HTTP 500

- **Síntoma:** ciertos pedidos fallaban con `NullReferenceException`: unos al usar el cupón `PROMO50` y otros cuando el cliente no tenía correo.
- **Causa raíz:** el servicio usaba `cupon.FechaExpiracionUtc` sin comprobar si el cupón existía y llamaba `ToUpper()` sobre un email nullable.
- **Archivo:** `src/MercadoVerde.Application/Services/PedidoService.cs`.
- **Corrección:** ahora un código de cupón inexistente simplemente no aplica descuento y el comprobante usa `(sin correo)` cuando el cliente no tiene email. De esta forma el pedido no falla por datos opcionales o por una campaña que todavía no fue cargada en la base.
- **Verificación:** activé `TICK203_CuponInexistente_NoLanzaNullReference` y agregué `TICK203_ClienteSinCorreo_NoLanzaNullReference`.
- **Posible regresión:** ignorar un cupón inexistente evita el 500, pero puede ocultar un error de configuración de Marketing. Como mejora posterior, devolvería una respuesta de validación clara y registraría el código rechazado sin exponer información sensible.

### TICK-204 - El reporte tarda demasiado

- **Síntoma:** el reporte tardaba cerca de un minuto y podía superar el timeout de 30 segundos.
- **Causa raíz:** `ReporteService` materializaba todos los pedidos y luego hacía una consulta para las líneas y otra para el cliente por cada pedido. Esto generaba un patrón N+1.
- **Archivo:** `src/MercadoVerde.Application/Services/ReporteService.cs`.
- **Corrección:** reemplacé el `foreach` y las consultas individuales por una sola consulta con joins y agrupaciones. La proyección conserva el mismo contrato: una fila por pedido, nombre del cliente, suma de artículos y total.
- **Verificación:** agregué `TICK204_ReporteDevuelveCantidadYCliente`, que comprueba los datos principales del reporte. En PostgreSQL también mediría el tiempo y revisaría el plan de ejecución con un rango grande.
- **Posible regresión:** el filtro actual conserva límites inclusivos (`>= desdeUtc` y `<= hastaUtc`). La definición del rango de fechas debe acordarse con Finanzas y probarse junto con la conversión de fechas del frontend.

### TICK-301 - El buscador del panel ejecuta cosas

- **Síntoma:** el panel podía interpretar como HTML el texto escrito en el buscador o el nombre de un producto recibido desde la API.
- **Causa raíz:** `buscador-productos.tsx` usaba `dangerouslySetInnerHTML` con datos no confiables. Eso permitía que una etiqueta con un evento, como un `onerror`, se ejecutara en el navegador.
- **Archivo:** `frontend/components/buscador-productos.tsx`.
- **Corrección:** eliminé `dangerouslySetInnerHTML` y rendericé el término y el nombre del producto como texto normal de React. React escapa esos valores y los muestra literalmente.
- **Verificación:** probaría el buscador con `<img src=x onerror=alert(1)>` y con un producto cuyo nombre contenga HTML. El texto debe mostrarse sin ejecutar código.
- **Posible regresión:** si en el futuro se necesita HTML enriquecido para una descripción, no se debe reutilizar este patrón; tendría que sanitizarse explícitamente con una política definida por Seguridad.

### TICK-303 - Se crearon dos pedidos iguales

- **Síntoma:** al hacer doble clic mientras la API respondía lento, el panel podía enviar dos solicitudes para el mismo pedido.
- **Causa raíz:** el botón de confirmación no estaba deshabilitado durante el envío y `enviar` no tenía una guarda contra llamadas simultáneas.
- **Archivo:** `frontend/components/crear-pedido-form.tsx`.
- **Corrección:** agregué un bloqueo inmediato con `useRef`, deshabilité el botón mientras la petición está en curso y añadí un `finally` para liberar el bloqueo aunque la API falle. Así la interfaz permite como máximo una solicitud activa por formulario.
- **Verificación:** probaría haciendo doble clic con la API lenta y revisaría en la pestaña Network que solo exista un `POST /api/pedidos`. También comprobaría que el botón vuelva a estar disponible después de una respuesta exitosa o de un error.
- **Posible regresión:** esta protección evita duplicados accidentales en la interfaz, pero no reemplaza la idempotencia del backend. Un reintento después de un timeout podría seguir siendo ambiguo si la primera solicitud sí llegó a procesarse.

### TICK-302 - Los montos del panel no cuadran

- **Síntoma:** el subtotal de una línea podía mostrarse como `149.70000000000002` y el total estimado del panel podía diferir del total calculado por la API.
- **Causa raíz:** el frontend trabajaba con `number` sin redondear los resultados intermedios y calculaba el impuesto sobre el subtotal bruto, mientras el backend lo calcula sobre el subtotal después del descuento.
- **Archivo:** `frontend/lib/money.ts` y `frontend/components/crear-pedido-form.tsx`.
- **Corrección:** agregué redondeo a centavos en el subtotal, descuento, base imponible, impuesto y total. También cambié el cálculo para usar `subtotal - descuento` antes del IVA y mostré el subtotal de cada línea con formato de moneda.
- **Verificación:** probaría productos con precios como $49.90 y cantidades mayores, además de un cupón de 10%. Compararía subtotal, impuesto y total del panel contra la respuesta de la API, verificando siempre dos decimales.
- **Posible regresión:** el porcentaje de cupón sigue siendo una estimación ingresada manualmente en el panel y puede no representar un cupón válido. La fuente final debe seguir siendo el total devuelto por el backend; la Parte 4 agregará también el límite de descuento de $15.00.

### TICK-309 - Se cuelan pedidos con cantidades inválidas

- **Síntoma:** el formulario permitía confirmar cantidades vacías, cero o negativas, y el cálculo podía terminar mostrando valores sin sentido.
- **Causa raíz:** el campo aceptaba cualquier valor y convertía una entrada vacía en `NaN` mediante `parseInt`. Además, el botón no comprobaba que el cliente y las líneas fueran válidos.
- **Archivo:** `frontend/components/crear-pedido-form.tsx`.
- **Corrección:** configuré el campo para aceptar enteros desde 1, convertí la entrada vacía a un valor inválido controlado, validé cliente y líneas antes de confirmar, y deshabilité el botón cuando el formulario no cumple esas reglas. También agregué `aria-invalid` y un mensaje visible para el agente.
- **Verificación:** probaría vacío, `0`, `-1`, `1.5` y un valor válido. En los primeros casos el botón debe permanecer deshabilitado y no debe salir ningún `POST`; con una cantidad válida debe poder continuar.
- **Posible regresión:** esta validación mejora la experiencia, pero no es una barrera de seguridad. El backend debe rechazar también cantidades inválidas, líneas vacías y clientes inexistentes si alguien llama la API fuera del panel.

### TICK-305 - Cuando la API falla, el panel no dice nada

- **Síntoma:** si la API estaba caída o devolvía un error, el buscador y el reporte podían mostrarse como si simplemente no existieran resultados. En el formulario de pedidos tampoco se mostraba un mensaje útil.
- **Causa raíz:** `api.ts` capturaba los errores de red de búsquedas y reportes y devolvía `[]`. Además, ninguna llamada comprobaba `res.ok`, por lo que una respuesta HTTP 4xx/5xx podía tratarse como exitosa.
- **Archivo:** `frontend/lib/api.ts`, `frontend/components/buscador-productos.tsx`, `frontend/components/crear-pedido-form.tsx` y `frontend/components/reporte-ventas.tsx`.
- **Corrección:** eliminé los `catch` silenciosos, añadí una validación común de respuestas HTTP y dejé que los errores lleguen a cada pantalla. El buscador, el formulario y el reporte ahora muestran un mensaje visible y el reporte/buscador distinguen el error de una lista vacía.
- **Verificación:** detendría la API o simularía respuestas 500 y confirmaría que el panel muestre el error, que no presente “0 resultados” como respuesta válida y que el botón vuelva a habilitarse al terminar la petición.
- **Posible regresión:** el mensaje mostrado es intencionalmente general y no incluye detalles internos de la API. Para soporte agregaría logging centralizado o un identificador de incidente, sin exponer trazas al usuario.

### TICK-306 - El reporte no incluye los pedidos del último día

- **Síntoma:** al seleccionar una fecha final, el reporte omitía los pedidos creados durante ese día. El agente debía seleccionar el día siguiente para verlos.
- **Causa raíz:** el campo de fecha envía una fecha sin hora y ASP.NET la interpreta a medianoche. El filtro usaba `<= hastaUtc`, por lo que solo incluía exactamente las 00:00 del día final.
- **Archivo:** `src/MercadoVerde.WebApi/Controllers/ApiControllers.cs` y `src/MercadoVerde.Application/Services/ReporteService.cs`.
- **Corrección:** el controlador convierte la fecha final en el inicio del día siguiente y el servicio usa un límite superior exclusivo (`< hastaUtc`). De esta forma se incluye todo el día seleccionado sin depender de una hora artificial como 23:59:59.
- **Verificación:** crear un pedido a las 00:00, otro durante el día y otro al día siguiente. Consultar el reporte con la fecha del primer día y comprobar que incluya los dos primeros, pero no el tercero.
- **Posible regresión:** la conversión usa UTC porque `Pedido.FechaUtc` se almacena en UTC. Si Finanzas define el día según la hora local de El Salvador, habrá que convertir explícitamente el rango local a UTC antes de consultar.

### TICK-308 - El panel dice “en stock” aunque queda poco

- **Síntoma:** el catálogo mostraba el indicador verde para cualquier stock mayor que cero. Así, un producto con una o dos unidades se veía igual que uno con existencias suficientes.
- **Causa raíz:** `buscador-productos.tsx` solo distinguía entre `Stock > 0` y `Stock = 0`; no existía una categoría para stock bajo.
- **Archivo:** `frontend/components/buscador-productos.tsx`.
- **Corrección:** cambié la condición para que el indicador sea verde solo cuando hay más de dos unidades. Con una o dos unidades muestra “stock bajo” y con cero muestra “Sin stock”. La cantidad sigue viniendo de la respuesta de la API.
- **Verificación:** buscaría productos con stock 0, 1, 2 y 3, y comprobaría que cada uno muestre el estado correspondiente y el color esperado.
- **Posible regresión:** el umbral de dos unidades es una regla del panel y puede variar según el producto. Si el negocio necesita umbrales por categoría, convendría recibir esa configuración desde backend.

### TICK-304 - El reporte deja el navegador pegado

- **Síntoma:** al recibir un reporte grande, el navegador intentaba renderizar todas las filas de una sola vez y la pestaña podía congelarse.
- **Causa raíz:** `ReporteVentas` recorría todo el arreglo recibido y creaba una fila de tabla por cada registro. Con cientos de miles de pedidos, el costo de renderizado y el uso de memoria del DOM crecen demasiado.
- **Archivo:** `frontend/components/reporte-ventas.tsx`.
- **Corrección:** limité la tabla a 100 filas por página y agregué navegación anterior/siguiente. El total general y la cantidad total de pedidos siguen calculándose con todas las filas recibidas, pero el DOM solo mantiene visible la página actual.
- **Verificación:** probaría el reporte con más de 100 filas y comprobaría que solo se rendericen las filas de la página actual, que la navegación funcione y que el total general no cambie al cambiar de página.
- **Posible regresión:** la API todavía envía el conjunto completo al navegador. Para volúmenes realmente grandes, el siguiente paso debe ser paginación en backend o un endpoint resumido, para reducir también el tiempo de red y memoria de la aplicación.

## Parte 4 - Tope de descuento

- **Regla:** ningún cupón puede aplicar un descuento mayor a `$15.00` por pedido, aunque su porcentaje genere un valor superior.
- **Dónde lo puse:** en `PedidoService`, justo después de calcular el descuento porcentual y antes de calcular la base imponible, el impuesto y el total. La regla queda en backend para que también se cumpla cuando alguien consume la API sin utilizar el panel.
- **Constancia:** el valor final se guarda en `Pedido.Descuento`, por lo que queda asociado al pedido persistido y puede ser revisado por soporte o Finanzas. No agregué una tabla de auditoría para este cambio porque el modelo actual no tiene ese concepto; si se necesita saber también que se aplicó el tope, agregaría un evento o campo de auditoría separado.
- **Verificación:** agregué `Parte4_DescuentoNoSuperaLos15Dolares`. Con un producto de `$200` y un cupón de 50%, el descuento guardado es `$15.00`, la base imponible es `$185.00`, el impuesto es `$24.05` y el total es `$209.05`.
- **Posible regresión:** si el porcentaje del cupón es negativo o mayor que 100, todavía falta validarlo como parte del hardening de pedidos. El tope no sustituye esa validación.

## Parte 5 - Comunicación y cierre

### RCA técnico - TICK-205

- **Causa:** cuando la pasarela de pagos lanzaba una excepción, `PedidoService` atrapaba el error y marcaba el pedido como `Pagado`. Además, la referencia devuelta por una aprobación no se guardaba en el pedido.
- **Impacto:** Conciliación podía encontrar pedidos pagados sin evidencia del proveedor. Esto hacía imposible saber rápidamente si el dinero había ingresado y podía generar diferencias financieras.
- **Corrección:** el pedido ahora queda `Pendiente` cuando ocurre un timeout. Solo se marca como `Pagado` si la pasarela responde aprobado y entrega una referencia válida. Esa referencia se almacena en `Pedido.ReferenciaPago`.
- **Acción preventiva:** agregar una prueba automatizada para aprobación, rechazo y timeout, además de una alerta para cualquier pedido `Pagado` sin referencia. Como mejora adicional, implementaría idempotencia y un proceso de conciliación para los pedidos `Pendiente`, evitando cobros duplicados durante los reintentos.

### Mensaje para el área de negocio

Detectamos que algunos pedidos podían aparecer como pagados aunque el proveedor de pagos no hubiera confirmado la operación. Corregimos el flujo para que un pedido solo quede pagado cuando exista una confirmación válida y una referencia de la pasarela. Los casos que quedaron pendientes deben ser revisados por Finanzas antes de reintentarse, para evitar un cobro duplicado. También revisaremos los pedidos históricos que no tengan referencia.

## Base de datos

- No se agregan campos nuevos ni migraciones al esquema actual.
- La solución conserva `EnsureCreated()` para mantener la inicialización original de la prueba.
- En TICK-205 la referencia de pago se utiliza únicamente durante la operación para decidir el estado del pedido; no se persiste en una columna nueva.

