# HALLAZGOS — <Catalina>

## Parte 0 — Conozco el sistema
- Flujo de `POST /api/pedidos`: 
1. PedidosController recibe la solicitud y llama a PedidoService.CrearPedido().
2. En PedidoService se valida el cliente y se buscan los productos.
3. Se construyen las lineas y se calcula subtotal.
4. Si hay cupón, PedidoService lo busca y valida.
5. Se calcula impuesto y total.
6. El cobro se envía a PasarelaPagoService.
7. El stock se descuenta con InventarioService.DescontarStock().
8. PedidoService genera el comprobante y guarda el pedido con TiendaDbContext.
9. PedidosController devuelve el resultado.


- Servicios y responsabilidades: 
PedidosController: recibe la petición.
PedidoService: coordina el proceso del pedido.
InventarioService: valida y descuenta stock.
PasarelaPagoService: realiza el cobro simulado.
TiendaDbContext: consulta y guarda datos.

- Dónde vive la lógica de cobro, inventario e impuestos:

Cobro: PedidoService.cs y PasarelaPagoService.cs.
Inventario: InventarioService.cs.
Impuestos: PedidoService.cs.




## Parte 1 — Triage y priorización

| Orden | Ticket   |               Severidad / Impacto                                                |  Urgencia | Contención inmediata                                             | Escalo a            |
|-------|----------|----------------------------------------------------------------------------------|-----------|------------------------------------------------------------------|---------------------|
| 1     | TICK-206 | Crítica / Posible acceso no esperado a datos                                     | Inmediata | Limitar temporalmente el buscador y revisar actividad sospechosa | Seguridad           |
| 2     | TICK-205 | Crítica / Riesgo financiero por pedidos marcados como pagados sin confirmación   | Inmediata | Revisar pedidos pagados sin referencia y detener su despacho     | Finanzas            |
| 3     | TICK-201 | Alta / Venta de productos sin existencia e inventario incorrecto                 |  Alta     | Revisar stock real y pedidos afectados                           | Logística           |
| 4     | TICK-202 | Alta / Cobros e impuestos incorrectos                                            |  Alta     | Revisar pedidos con cupón y validar temporalmente los totales    | Finanzas            |
| 5     | TICK-203 | Alta / Pedidos bloqueados por errores 500                                        |  Alta     | Identificar cliente y cupón afectados                            | Atención al Cliente |
| 6     | TICK-204 | Media / Reportes lentos o que expiran                                            |  Media    | Consultar rangos de fechas más pequeños mientras se corrige      | Finanzas            |





## Parte 2 — Hipótesis de causa raíz



### TICK-206 — El buscador hace cosas raras

- **Sospecho:** `<ProductoRepository.cs/BuscarPorNombre()>` porque el texto ingresado se concatena directamente en una consulta SQL que se ejecuta mediante `FromSqlRaw()`.
- **Evidencia:** `Dato del ticket: al escribir ciertos caracteres en el buscador se obtienen resultados extraños o errores y Seguridad solicita revisarlo con prioridad.`
- **Reproducción:** realizar una búsqueda normal con `mouse` y luego probar caracteres especiales como `'`, verificando si PostgreSQL devuelve un error o resultados inesperados.


### TICK-205 — Un pedido quedó 'Pagado' pero el dinero nunca entró

- **Sospecho:** `<PedidoService.cs/CrearPedido()>` porque cuando la pasarela falla, el manejo de la excepción puede dejar el pedido con estado `Pagado`.
- **Evidencia:** `Log: "Pedido 1190 creado estado=Pagado" y "Pedido 1190 marcado Pagado pero la pasarela no devolvió referencia."`
- **Reproducción:** crear pedidos hasta provocar una falla de la pasarela y comprobar si alguno queda como `Pagado` sin referencia de cobro.


### TICK-201 — Vendimos un monitor que no teníamos

- **Sospecho:** `<InventarioService.cs/DescontarStock()>` porque la consulta y actualización del stock se realizan por separado y dos pedidos concurrentes pueden trabajar con la misma existencia.
- **Evidencia:** `Log: Pedido 1102 creado estado=Pagado, Pedido 1103 creado estado=Pagado y Producto 4 (Monitor 24") Stock resultante = -1.`
- **Reproducción:** dejar una sola unidad disponible del Monitor 24" y enviar dos pedidos al mismo tiempo; después revisar si ambos fueron aceptados y el stock quedó negativo.


### TICK-202 — El cobro con cupón no cuadra

- **Sospecho:** `<PedidoService.cs/CrearPedido()>` porque el impuesto se calcula sobre el subtotal antes de aplicar el descuento y la vigencia del cupón compara una fecha UTC con `DateTime.Now`.
- **Evidencia:** `Dato del ticket: Finanzas reporta que con BIENVENIDA10 el impuesto sale más caro de lo esperado y que la vigencia del cupón cambia según la hora del día.`
- **Reproducción:** crear un pedido con `BIENVENIDA10`, calcular manualmente subtotal, descuento, impuesto y total y compararlos con la API. También probar un cupón cercano a su fecha de expiración.


### TICK-203 — Algunos pedidos truenan con error 500

- **Sospecho:** `<PedidoService.cs/CrearPedido() y GenerarLineaComprobante()>` porque se utilizan valores nulos sin validarlos antes.
- **Evidencia:** `Log: cliente=2 genera NullReferenceException en GenerarLineaComprobante(). PROMO50 genera NullReferenceException en CrearPedido(), línea 64.`
- **Reproducción:** crear un pedido con `clienteId = 2` y otro utilizando `PROMO50`, verificando el error producido en cada caso.


### TICK-204 — El reporte de ventas se cuelga

- **Sospecho:** `<ReporteService.cs/GenerarReporteVentas()>` porque por cada pedido se realizan consultas adicionales para obtener sus líneas y cliente.
- **Evidencia:** `Log: GET /api/reportes/ventas desde=2026-01-01 hasta=2026-06-02. Duración: 54.812 s (timeout cliente=30s).`
- **Reproducción:** ejecutar un reporte con un rango pequeño y luego otro de varios meses, comparando el tiempo y las consultas realizadas a PostgreSQL.



## Parte 3 (y 6) — Correcciones


### TICK-206 — <El buscador hace cosas raras> · commit `<4f4952c>`
- **Síntoma:** Al ingresar ciertos caracteres en el buscador se obtenían errores o resultados inesperados

- **Causa raíz:** `<ProductoRepository.cs:23-24>` — se construye la consulta SQL concatenando directamente el término recibido y luego se ejecuta con FromSqlRaw()

- **Corrección:** Antes el texto ingresado por el usuario se agregaba directamente al SQL; ahora el término se envía como parámetro, evitando que pueda alterar la consulta.


### TICK-205 — <Un pedido quedó Pagado pero el dinero nunca entró> · commit `<59f824c>`
- **Síntoma:** Un pedido podía quedar como Pagado aunque la pasarela no hubiera confirmado correctamente el cobro.

- **Causa raíz:** `<PedidoService.cs:86-89>` — cuando ocurría una excepción al cobrar, el bloque catch asignaba igualmente el estado Pagado. Además, en PedidoService.cs:93-94 se descontaba inventario sin comprobar que el pago hubiera sido aprobado.

- **Corrección:** Antes un fallo de la pasarela terminaba marcando el pedido como pagado y el stock se descontaba igualmente; ahora solo se considera pagado y se descuenta inventario cuando el cobro fue aprobado.

### TICK-201 — <Vendimos un monitor que no teníamos> · commit `<>`
- **Síntoma:** Dos pedidos casi simultáneos podían vender más unidades de las disponibles y dejar el stock negativo

- **Causa raíz:** `<InventarioService.cs:24-29>` — Primero se validaba el stock y después se modificaba y guardaba, permitiendo que dos solicitudes concurrentes trabajaran con la misma existencia.

- **Corrección:** Antes el stock se consultaba y luego se actualizaba en pasos separados; ahora la validación y el descuento se realizan en una sola operación condicional para evitar vender más unidades de las disponibles.


### TICK-202 — <El cobro con cupón no cuadra> · commit `<cdce058>`
- **Síntoma:** El impuesto de pedidos con cupón era mayor al esperado y la vigencia podía cambiar según la hora.

- **Causa raíz:** `<PedidoService.cs:62>` — FechaExpiracionUtc se comparaba con DateTime.Now 
                  `<PedidoService.cs:68-69>` - El impuesto se calculaba sobre el subtotal antes de restar el descuento.

- **Corrección:** Antes el impuesto se calculaba sobre el subtotal completo y la vigencia usaba hora local; ahora primero se aplica el descuento, luego se calcula el impuesto y la fecha se compara con DateTime.UtcNow.


### TICK-203 — <Algunos pedidos truenan con error 500> · commit `<62b5d46>`
- **Síntoma:** Algunos pedidos generan error 500 con un cliente específico y con el cupón PROMO50

- **Causa raíz:** `<PedidoService.cs:59-62>` — El cupón podía ser null y se utilizaban sus propiedades sin validarlo
                  `<PedidoService.cs:109-110>` — Se utilizaba cliente.Email.ToUpper() sin comprobar que el correo tuviera valor.

- **Corrección:** Antes el código usaba directamente el cupón y el correo aunque pudieran ser nulos; ahora se validan esos valores antes de utilizarlos y se evita que provoquen NullReferenceException.


### TICK-204 — <El reporte de ventas se cuelga> · commit `<b39e286>`
- **Síntoma:** Los reportes de rangos grandes tardaban casi un minuto y podían superar el tiempo de espera.

- **Causa raíz:** `<ReporteService.cs:32-37>` —Dentro del recorrido de pedidos se volvía a consultar la base para obtener las líneas y el cliente de cada pedido.

- **Corrección:** Antes se hacían consultas adicionales por cada pedido; ahora la información del reporte se obtiene directamente en una sola consulta proyectada desde Entity Framework.



### HARDENING — <Rechazar pedidos sin líneas> · commit `<d02fd9c>`
- **Síntoma:** No existía una validación previa que obligara al pedido a tener productos.

- **Causa raíz:** `<PedidoService.cs:39>` — Se comenzaba directamente a recorrer dto.Lineas sin validar antes que tuviera elementos.

- **Corrección:** Antes el sistema intentaba procesar cualquier lista recibida; ahora se valida que el pedido tenga al menos una línea antes de continuar.



### FRONTEND

### TICK-301 — El buscador del panel ejecuta cosas · commit `<b244f85>`
- **Síntoma:** Al buscar texto con etiquetas HTML, el panel podía interpretarlo y ejecutarlo en lugar de mostrarlo como texto.

- **Causa raíz:** `<buscador-productos.tsx>` — se utilizaba `dangerouslySetInnerHTML` para mostrar tanto el término de búsqueda como el nombre del producto.

- **Corrección:** antes el contenido se insertaba como HTML; ahora se renderiza directamente con React, por lo que se trata como texto y no se ejecuta.



### TICK-303 — Se crearon dos pedidos iguales · commit `<caf7f08>`
- **Síntoma:** Al hacer clic dos veces rápido en “Confirmar y cobrar pedido”, el panel podía enviar dos veces la misma solicitud y crear pedidos duplicados.

- **Causa raíz:** `<crear-pedido-form.tsx>` — aunque existe el estado `enviando`, no se utilizaba para impedir una segunda ejecución de `enviar()` ni para deshabilitar el botón mientras la solicitud estaba en proceso.

- **Corrección:** antes el botón seguía habilitado durante el envío y permitía ejecutar nuevamente la creación del pedido; ahora se bloquea mientras `enviando` está activo y solo vuelve a habilitarse cuando termina la solicitud.


### TICK-309 — Se cuelan pedidos con cantidades inválidas · commit `<0bd3449>`

- **Síntoma:** El panel permitía ingresar cantidades en `0`, negativas o inválidas y aun así intentar confirmar el pedido.

- **Causa raíz:** `<crear-pedido-form.tsx>` — el campo de cantidad no tenía un valor mínimo y la función `enviar()` no validaba que las cantidades fueran mayores que cero antes de mandar el pedido a la API.

- **Corrección:** antes cualquier valor ingresado en cantidad podía enviarse al backend; ahora se valida que todas las cantidades sean enteras y mayores que cero antes de permitir confirmar el pedido.


### TICK-305 — Cuando la API falla, el panel no dice nada · commit `<ba6c689>`

- **Síntoma:** Cuando la API fallaba, el panel podía mostrar `0 resultados`, quedar vacío o no indicar que ocurrió un error.

- **Causa raíz:** `<api.ts y componentes que consumen la API>` — los errores de las peticiones se ocultaban o se convertían en respuestas vacías, por lo que el usuario no podía distinguir entre “no hay datos” y “la API falló”.

- **Corrección:** antes una falla de la API podía terminar mostrándose como una lista vacía o sin mensaje; ahora los errores se propagan y se muestran de forma visible en el panel para indicar que la operación no pudo completarse.


### TICK-302 — Los montos del panel se ven raros y no cuadran · commit `<fc8d5f9>`

- **Síntoma:** Algunas líneas del pedido mostraban valores con muchos decimales y el total estimado del panel podía ser diferente al total calculado por la API.

- **Causa raíz:** `<crear-pedido-form.tsx / money.ts>` — el subtotal de cada línea se mostraba directamente con la multiplicación `precioUnitario * cantidad` sin formato de moneda, y el cálculo local del total no seguía la misma lógica utilizada por el backend.

- **Corrección:** antes los valores de las líneas se mostraban sin formato y el panel hacía un cálculo diferente al de la API; ahora los montos se muestran con formato de moneda y el total estimado utiliza el mismo orden de cálculo de descuento e impuesto que el backend.


### TICK-307 — El buscador se comporta raro al escribir rápido · commit `<d59f081>`

- **Síntoma:** Al escribir rápido en el buscador podían aparecer resultados de una búsqueda anterior y además se enviaban muchas solicitudes a la API.

- **Causa raíz:** `<buscador-productos.tsx:28-40>` — el `useEffect` ejecuta `buscarProductos(termino)` en la línea `35` cada vez que cambia `termino`, y no existe ningún control para cancelar o ignorar respuestas anteriores.

- **Corrección:** antes se enviaba una petición por cada cambio del texto y una respuesta antigua podía reemplazar a una más reciente; ahora se agrega una pequeña espera antes de buscar y se evita actualizar resultados con respuestas anteriores.


### TICK-306 — El reporte no incluye los pedidos del último día · commit `<e67db44>`

- **Síntoma:** Al seleccionar una fecha final, los pedidos realizados durante ese mismo día podían quedar fuera del reporte.

- **Causa raíz:** `<api.ts:36>` — el parámetro `hasta` se enviaba directamente en la URL sin completar la hora final del día, por lo que el rango podía terminar en las `00:00` de esa fecha.

- **Corrección:** antes se enviaba únicamente la fecha seleccionada; ahora la fecha `hasta` se completa hasta el final del día antes de enviarla a la API, para incluir todos los pedidos realizados durante esa fecha.

### TICK-304 — El reporte deja el navegador pegado · commit `<8b7fd35>`

- **Síntoma:** Al generar un reporte con muchas ventas, la pestaña podía ponerse lenta o dejar de responder.

- **Causa raíz:** `<reporte-ventas.tsx:41 y 98-104>` — el componente calcula el total recorriendo todas las filas y luego usa `filas.map(...)` para renderizar todos los registros del reporte al mismo tiempo.

- **Corrección:** antes el navegador procesaba y mostraba todas las filas de una sola vez; ahora se limita la cantidad de registros que se renderizan por página para reducir la carga en la interfaz.

### TICK-308 — El panel dice “en stock” aunque casi no queda · commit `<da9738a>`

- **Síntoma:** El panel mostraba el mismo indicador de “en stock” aunque solo quedaran 1 o 2 unidades, sin advertir que la existencia era baja.

- **Causa raíz:** `<buscador-productos.tsx:97-99>` — el indicador solo distingue entre `Stock > 0` y `Stock = 0`, por lo que cualquier cantidad positiva se muestra como disponible sin considerar stock bajo.

- **Corrección:** antes cualquier cantidad mayor que cero se mostraba como stock normal; ahora se diferencia cuando quedan pocas unidades y se muestra una advertencia de stock bajo.

### HARDENING — Validar rango de fechas del reporte · commit `<ee993d4>`

- **Síntoma:** El panel permitía solicitar un reporte con una fecha `desde` mayor que la fecha `hasta`.

- **Causa raíz:** `<reporte-ventas.tsx:28-36>` — antes de llamar a `obtenerReporteVentas(desde, hasta)` no se validaba que el rango de fechas fuera correcto.

- **Corrección:** antes cualquier combinación de fechas podía enviarse a la API; ahora se valida que `desde` no sea posterior a `hasta` antes de generar el reporte.




## Parte 4 — Tope de descuento
- Dónde lo puse y por qué: La regla se agregó en PedidoService.cs, en la parte donde se calcula el descuento del cupón, porque es donde actualmente vive esa lógica. Primero se calcula el descuento normal y, si supera $15.00, se limita a ese valor. También se deja un registro en los logs cuando se aplica el tope

- Cómo lo probaría: En un pedido donde el descuento sea menor a $15, otro donde sea exactamente $15 y otro donde lo supere. En el último caso verificaría que el descuento final sea $15.00 y que quede registrado en los logs.


## Parte 5 — Comunicación
- **RCA (equipo técnico):** En PedidoService, cuando la pasarela de pago generaba una excepción, el bloque de manejo de error marcaba el pedido como Pagado, aunque no existiera confirmación del cobro. Esto podía provocar diferencias de conciliación y riesgo de despachar pedidos sin pago confirmado. Se corrigió para que un pedido solo quede como Pagado cuando la pasarela aprueba el cobro y para evitar descontar inventario cuando el pago no fue confirmado. Como acción preventiva, agregaría una prueba automatizada que simule una falla de la pasarela y verifique que el pedido nunca termine en estado Pagado.
- **Mensaje a negocio:** Se identificó que, en algunos casos de falla de la pasarela, el sistema podía mostrar un pedido como pagado sin tener confirmación del cobro. Se corrigió el comportamiento para que un pedido solo se marque como pagado cuando exista una respuesta exitosa. También se evita afectar el inventario cuando el pago no ha sido confirmado. Los pedidos normales continúan procesándose de la misma manera.



