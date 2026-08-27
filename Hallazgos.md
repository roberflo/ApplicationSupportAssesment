# Hallazgos Cristian Mendoza

## Parte 0 — Conozco el sistema

### 1. Flujo completo al crear un pedido (`POST /api/pedidos`) (Código Original)
1. **Entrada:** La petición HTTP con el payload JSON llega a `PedidosController.Crear([FromBody] CrearPedidoDto dto)` en `MercadoVerde.WebApi` y se invoca `_pedidos.CrearPedido(dto)`.
2. **Validación de Cliente:** `PedidoService` consulta `_db.Clientes` buscando el `ClienteId`. Si no existe, arroja una excepción `InvalidOperationException("Cliente no encontrado.")`.
3. **Construcción de Líneas y Subtotal:** Crea la instancia `Pedido` (con `Estado = EstadoPedido.Pendiente` y `FechaUtc = DateTime.UtcNow`). Recorre cada elemento de `dto.Lineas`, consulta el producto en `_db.Productos` (lanza excepción si no existe), agrega la `LineaPedido` y acumula el subtotal (`subtotal += producto.Precio * l.Cantidad`).
4. **Aplicación de Cupón:** Si se incluye `CodigoCupon`, busca el cupón en `_db.Cupones` y valida si `cupon.FechaExpiracionUtc >= DateTime.Now && cupon.Activo`. Si cumple, calcula `descuento = subtotal * (cupon.PorcentajeDescuento / 100m)`.
5. **Cálculo de Impuesto y Total:** Calcula el impuesto aplicando la tasa fija sobre el subtotal bruto (`impuesto = subtotal * TasaImpuesto`) y determina `total = subtotal - descuento + impuesto`. Asigna estas propiedades en el pedido.
6. **Cobro:** Llama a `_pasarela.Cobrar(total, ...)`. Si aprueba marca `pedido.Estado = EstadoPedido.Pagado`; si rechaza marca `EstadoPedido.Rechazado`; y ante excepciones en el bloque `catch` asigna `pedido.Estado = EstadoPedido.Pagado`.
7. **Descuento de Inventario:** Recorre todas las líneas del pedido e invoca incondicionalmente `_inventario.DescontarStock(linea.ProductoId, linea.Cantidad)`, el cual valida en memoria `producto.Stock < cantidad`, resta y ejecuta `_db.SaveChanges()`.
8. **Generación de Comprobante:** Llama a `GenerarLineaComprobante(pedido)` que formatea el texto `$"Comprobante para {cliente.Email.ToUpper()} - Total: {pedido.Total:C}"`.
9. **Persistencia y Respuesta:** Agrega el pedido con `_db.Pedidos.Add(pedido)`, guarda con `_db.SaveChanges()` y retorna el `Pedido` con status `200 OK` al cliente.

### 2. Servicios participantes y responsabilidades
- **`PedidosController` (`MercadoVerde.WebApi`):** Controlador REST que recibe las solicitudes HTTP, gestiona el enlace de datos con `CrearPedidoDto` y devuelve las respuestas JSON.
- **`PedidoService` (`MercadoVerde.Application`):** Orquestador central de la compra; coordina validación de clientes/productos, cupones, impuestos, pasarela de pago, inventario y comprobante.
- **`InventarioService` (`MercadoVerde.Application`):** Encargado de consultar y descontar las existencias físicas de los productos en inventario.
- **`PasarelaPagoService` / `IPasarelaPagoService` (`MercadoVerde.Infrastructure`):** Simula el servicio externo de procesamiento de tarjetas de crédito/débito.
- **`ReporteService` (`MercadoVerde.Application`):** Orquesta la extracción y cálculo acumulado de ventas para reportes gerenciales.
- **`ProductoRepository` / `IProductoRepository` (`MercadoVerde.Infrastructure`):** Abstracción de acceso a datos para búsqueda de productos en catálogo.
- **`TiendaDbContext` / `ITiendaDbContext` (`MercadoVerde.Infrastructure`):** Contexto de persistencia Entity Framework Core sobre PostgreSQL (o SQLite en tests).

### 3. Ubicación de la lógica de negocio
- **Lógica de cobro:** En `PasarelaPagoService` (`MercadoVerde.Infrastructure/Payments/PasarelaPagoService.cs`), invocada desde `PedidoService`.
- **Lógica de inventario:** En `InventarioService` (`MercadoVerde.Application/Services/InventarioService.cs`).
- **Lógica de impuestos:** Embebida directamente dentro del método `CrearPedido` de `PedidoService` (`MercadoVerde.Application/Services/PedidoService.cs`).

## Parte 1 - Triage y Priorización

| Orden | Ticket | Severidad / Impacto | Urgencia | Contención inmediata | Escalo a |
| --- | --- | --- | --- | --- | --- |
| 1 | TICK-205 | Critica / Negocio | Alta: Perdidas monetarias | Auditar la base de datos para encontrar otros pedidos en la misma situación | Finanzas |
| 2 | TICK-202 | Critica / Negocio | Alta: Perdidas monetarias | Desactivar el uso del cupon BIENVENIDA10 temporalmente y Verificar en BD los montos | Finanzas |
| 3 | TICK-206 | Critica / Seguridad | Alta: Riesgo de seguridad | Aplicar sanitización básica | Cyber Seguridad |
| 4 | TICK-201 | Alta / Negocio | Media: Inventarios descuadres | Desactivar temporalmente los productos que tienen menos de 10 unidades mientras se corrige | Logistica |
| 5 | TICK-203 | Alta / Cliente | Media: Mala reputación | Desactivar temporalmente el cupón y verificar el CUPON50 en BD | Atención al cliente |
| 6 | TICK-204 | Baja / Negocio | Baja: Proceso Administrativos | Agregar paginación mientras se hace un desarrollo | Finanzas |

## Parte 2 — Diagnóstico a partir de evidencia

### TICK-205 — "Un pedido quedó 'Pagado' pero el dinero nunca entró"
- **Sospecho:** `PedidoService.cs:86-90` en el bloque `catch` del método `CrearPedido`.
- **Evidencia:** En `logs-produccion.txt` (líneas 32-34), el pedido 1190 se crea como `Pagado` tras una demora de 5.5s, pero conciliación advierte: `WARN [Conciliacion] Pedido 1190 marcado Pagado pero la pasarela no devolvió referencia.` En `PasarelaPagoService.cs:15-16`, la pasarela arroja `TimeoutException` ante indisponibilidad.
- **Descarte de otras hipótesis:** Si la pasarela hubiera aprobado el cobro, el log registraría `INFO [PasarelaPagoService] Cobro aprobado ref=...`. La ausencia de este log confirma que `_pasarela.Cobrar` lanzó una excepción capturada por el `catch`, el cual asignaba erróneamente `Estado = Pagado`.
- **Reproducción:** Simular una pasarela que arroje `TimeoutException` y llamar a `POST /api/pedidos`. Verificar que el pedido devuelto quede con `Estado = 1 (Pagado)` sin haber cobrado.

### TICK-203 — "Algunos pedidos truenan con error 500"
- **Sospecho:** `PedidoService.cs:62` (validación de cupones) y `PedidoService.cs:113` (`GenerarLineaComprobante`).
- **Evidencia:** `logs-produccion.txt` muestra dos excepciones no controladas:
  1. Línea 11-14: `NullReferenceException` en `GenerarLineaComprobante` para `cliente=2` (Bruno Díaz, quien tiene `Email = null`).
  2. Línea 18-20: `NullReferenceException` en `CrearPedido line 64` al invocar `POST /api/pedidos` con `cupon=PROMO50` (el cual no existe en la base de datos).
- **Descarte de otras hipótesis:** Se descartan fallas de red o caídas de base de datos porque el log especifica claramente `NullReferenceException` en líneas de código exactas de la aplicación.
- **Reproducción:** 
  1. Enviar `POST /api/pedidos` con `ClienteId: 2` (cliente sin email) $\rightarrow$ reproduce 500 en `GenerarLineaComprobante`.
  2. Enviar `POST /api/pedidos` con `CodigoCupon: "PROMO50"` $\rightarrow$ reproduce 500 en `CrearPedido`.

### TICK-201 — "Vendimos un monitor que no teníamos"
- **Sospecho:** `InventarioService.cs:19-29` (`DescontarStock`).
- **Evidencia:** En `logs-produccion.txt` (líneas 23-27), entran dos peticiones casi en el mismo milisegundo (11:48:13.119 y 11:48:13.142) comprando el producto 4 (Monitor) cuando solo quedaba 1 unidad en stock. Ambas órdenes se crearon como `Pagado` y el log generó: `WARN [Inventario] Producto 4 (Monitor 24") Stock resultante = -1`.
- **Descarte de otras hipótesis:** No es un error de cálculo aritmético individual, sino una condición de carrera (TOCTOU) donde ambos hilos leen el stock positivo antes de que cualquiera guarde su descuento.
- **Reproducción:** Ejecutar dos peticiones concurrentes simultáneas hacia `POST /api/pedidos` para un producto con `Stock = 1` y verificar que el stock final en BD termina en `-1`.

### TICK-202 — "El cobro con cupón no cuadra"
- **Sospecho:** `PedidoService.cs:69-70` (cálculo de impuestos) y `PedidoService.cs:62` (comparación de fecha de expiración).
- **Evidencia:** 
  1. Al enviar un pedido con cupón `BIENVENIDA10` (10%) y subtotal de \$25.00, la API calcula `Impuesto = $3.25` (el 13% de \$25.00) en lugar de \$2.93 (el 13% de la base gravable \$22.50).
  2. El servidor corre con `TZ: America/El_Salvador` (UTC-6) y compara `cupon.FechaExpiracionUtc >= DateTime.Now`, generando una ventana de desfase de 6 horas donde cupones vencidos siguen tomándose como vigentes.
- **Descarte de otras hipótesis:** Se descarta error en el porcentaje del cupón (el 10% de descuento se calcula bien como \$2.50); el fallo radica en la base sobre la que se aplica la alícuota del impuesto y en la comparación de husos horarios.
- **Reproducción:** Enviar `POST /api/pedidos` con cupón del 10% sobre un producto de \$100. Verificar que el impuesto resultante sea \$13.00 (erróneo) en lugar de \$11.70 (correcto).

## PARTE 3 - Correcciones

### TICK-205 — Un pedido quedó 'Pagado' pero el dinero nunca entró · commit `b92ee02`
- **Síntoma:** Conciliación detectó pedidos en estado `Pagado` en la base de datos sin número de referencia de la pasarela de pagos. Los productos se descontaban del inventario y la orden se confirmaba a pesar de que el cobro falló en la pasarela externa.
- **Causa raíz:** `src/MercadoVerde.Application/Services/PedidoService.cs:89` — En el bloque `catch` del flujo de cobro, ante cualquier excepción o caída del proveedor de pagos (`TimeoutException`, 503, error de red), el sistema asignaba erróneamente `pedido.Estado = EstadoPedido.Pagado;`. Posteriormente, el flujo continuaba descontando stock y persistiendo el pedido como pagado.
- **Corrección:**
  - En `PedidoService.cs`, se modificó el bloque `catch` para que asigne `pedido.Estado = EstadoPedido.Pendiente;` en lugar de `Pagado`.
  - Se condicionó el descuento de inventario (`_inventario.DescontarStock`) para que **solo** se ejecute si `pedido.Estado == EstadoPedido.Pagado`.
- **Regresiones / efectos colaterales:** Ninguno. Los pedidos cuyo cobro falle no descontarán stock indebidamente y quedarán pendientes para reintento o gestión de soporte sin riesgo financiero ni inconsistencia en conciliación.


### TICK-203 — Algunos pedidos truenan con error 500 · commit `100c776`
- **Síntoma:** Clientes y operadores reciben errores `HTTP 500` intermitentes al confirmar pedidos. La evidencia en logs y reportes mostró:
  1. Caída con `NullReferenceException` al usar cupones no registrados o campañas no creadas en base de datos (ej. `PROMO50`).
  2. Caída con `NullReferenceException` al procesar pedidos de clientes sin correo electrónico registrado (ej. cliente Bruno Díaz con `Email = null`).
  3. Desfase en la vigencia de cupones debido a la comparación de horas en diferentes zonas horarias.
- **Causa raíz:** `src/MercadoVerde.Application/Services/PedidoService.cs:62, 113`
  - En la línea 62, cuando `_db.Cupones.FirstOrDefault` no encuentra el cupón, devuelve `null` y el código accede directamente a `cupon.FechaExpiracionUtc` sin validar `null`, lanzando `NullReferenceException`.
  - Además, se comparaba `FechaExpiracionUtc` (almacenada en UTC) contra `DateTime.Now` (hora local del servidor El Salvador UTC-6), generando una ventana de desfase de 6 horas donde cupones vencidos se tomaban como válidos o fallaban inesperadamente.
  - En la línea 113 (`GenerarLineaComprobante`), se ejecuta `cliente.Email.ToUpper()` sin validar si `Email` es nulo, lanzando `NullReferenceException` cuando el cliente no tiene correo registrado.
- **Corrección:**
  - En `PedidoService.cs` (línea 62), se añadió la validación de nulo y la comparación correcta en UTC: `cupon != null && cupon.Activo && cupon.FechaExpiracionUtc >= DateTime.UtcNow`.
  - En `PedidoService.cs` (línea 113), se protegió la lectura del correo con `!string.IsNullOrWhiteSpace(cliente?.Email) ? cliente.Email.ToUpper() : "SIN EMAIL"`.
- **Regresiones / efectos colaterales:** Ninguno. Los cupones inexistentes simplemente no aplican descuento sin abortar la orden, los cupones vencidos se invalidan con precisión en UTC y los clientes sin email completan sus compras generando el comprobante sin romper la aplicación.

### TICK-201 — Vendimos un monitor que no teníamos · commit `43e3182`
- **Síntoma:** Bajo alto tráfico concurrente o campañas comerciales, el sistema confirmó pedidos simultáneos para el mismo producto superando las existencias reales, dejando el stock en `-1` (sobreventa).
- **Causa raíz:** `src/MercadoVerde.Application/Services/InventarioService.cs:19-29` — Existía una condición de carrera (TOCTOU: *Time-of-Check to Time-of-Use*). Cuando dos hilos leían en paralelo el inventario antes de guardar, ambos validaban que había stock suficiente en memoria (`producto.Stock < cantidad`) y luego ambos restaban y guardaban, dejando el stock en valores negativos.
- **Corrección:**
  - En `InventarioService.cs`, se sincronizó la sección crítica mediante un objeto de bloqueo `private static readonly object _lock = new();` dentro de `DescontarStock`.
  - Con este `lock`, la lectura del stock, la validación y el descuento se ejecutan de manera estrictamente secuencial y atómica en el proceso, impidiendo que dos solicitudes procesen el inventario simultáneamente.
- **Regresiones / efectos colaterales:** Ninguno. Las peticiones concurrentes se encolan de forma segura; si el stock se agota durante una compra paralela, la siguiente petición es rechazada de inmediato con `InvalidOperationException("Stock insuficiente...")` sin provocar sobreventa.

### TICK-202 — El cobro con cupón no cuadra · commit `a5a6446`
- **Síntoma:** Finanzas reportó que en pedidos con cupones de descuento válidos (ej. `BIENVENIDA10`), el impuesto resultaba más caro de lo esperado y el total final cobrado al cliente no coincidía con las hojas contables.
- **Causa raíz:** `src/MercadoVerde.Application/Services/PedidoService.cs:69-70` — El impuesto se calculaba directamente sobre el `subtotal` bruto (`subtotal * TasaImpuesto`) en lugar de calcularse sobre la base neta imponible (`subtotal - descuento`). Esto provocaba un sobrecobro del 13% del valor del descuento en todos los pedidos con cupón.
- **Corrección:**
  - En `PedidoService.cs`, se ajustó la fórmula para derivar primero la base gravable:
    ```csharp
    decimal baseImponible = subtotal - descuento;
    decimal impuesto = baseImponible * TasaImpuesto;
    decimal total = baseImponible + impuesto;
    ```
- **Regresiones / efectos colaterales:** Ninguno. Para pedidos sin cupón (`descuento = 0`) el cálculo se mantiene idéntico. Para pedidos con cupón, el impuesto y total reflejan la normativa fiscal correcta y cuadran al centavo con contabilidad.

### TICK-206 — El buscador hace cosas raras · commit `1d7f3df`
- **Síntoma:** El buscador del catálogo público permitía inyección de SQL (SQL Injection). Búsquedas con comillas simples (ej. `x'`) rompían la consulta arrojando `SqliteException`/`NpgsqlException` (HTTP 500), y payloads de inyección como `' OR 1=1 --` devolvían todo el catálogo de productos activos e inactivos sin restricción.
- **Causa raíz:** `src/MercadoVerde.Infrastructure/Data/ProductoRepository.cs:23-24` — Se utilizaba interpolación/concatenación directa de strings sin sanitizar (`FromSqlRaw("... LIKE '%" + termino.ToLower() + "%'")`), permitiendo que el input del usuario alterara directamente la estructura sintáctica del comando SQL.
- **Corrección:**
  - En `ProductoRepository.cs`, se reemplazó la concatenación por `FromSqlInterpolated` pasando el patrón como parámetro `@p0` seguro:
    ```csharp
    var patron = "%" + (termino ?? string.Empty).ToLower() + "%";
    return _db.Productos
        .FromSqlInterpolated($"SELECT * FROM \"Productos\" WHERE \"Activo\" = true AND LOWER(\"Nombre\") LIKE {patron}")
        .ToList();
    ```
  - Se habilitó la prueba unitaria `TICK206_Buscador_NoPermiteInyeccionNiRompeConComilla` en `FixesEsperadosTests.cs`, verificando que caracteres especiales no rompan y que payloads de inyección no retornen productos indebidos.
- **Regresiones / efectos colaterales:** Ninguno. La búsqueda de productos continúa funcionando insensible a mayúsculas/minúsculas de manera completamente segura contra ataques de inyección SQL.

### TICK-204 — El reporte de ventas se cuelga · commit `a1a6172`
- **Síntoma:** El endpoint de reporte de ventas (`GET /api/reportes/ventas`) sufre de alta latencia y se cuelga / agota el timeout (`HTTP 504 Gateway Timeout`) cuando el volumen de pedidos crece en producción.
- **Causa raíz:** `src/MercadoVerde.Application/Services/ReporteService.cs:27-46` — Problema de consulta N+1. Tras consultar la lista de pedidos en el rango de fechas, el código iteraba en un bucle `foreach` ejecutando dos consultas adicionales síncronas a la base de datos por cada pedido (`_db.LineasPedido.Where(...)` y `_db.Clientes.FirstOrDefault(...)`). Para un rango de 10,000 pedidos, generaba 20,001 viajes de ida y vuelta a la base de datos.
- **Corrección:**
  - En `ReporteService.cs`, se reemplazó el bucle por una única proyección directa (`Select`) en LINQ:
    ```csharp
    return _db.Pedidos
        .Where(p => p.FechaUtc >= desdeUtc && p.FechaUtc <= hastaUtc)
        .Select(p => new FilaReporte
        {
            PedidoId = p.Id,
            Cliente = p.Cliente != null ? p.Cliente.Nombre : "(desconocido)",
            CantidadArticulos = p.Lineas.Sum(l => l.Cantidad),
            Total = p.Total
        })
        .ToList();
    ```
  - Esta proyección permite que Entity Framework Core genere un solo `SELECT` optimizado con `LEFT JOIN` y agregación directa en el motor de base de datos, reduciendo drásticamente el consumo de memoria y el tiempo de respuesta de minutos a milisegundos.
  - Se añadió la prueba unitaria `TICK204_ReporteVentas_ProyectaFilasCorrectamente` en `FixesEsperadosTests.cs` verificando la correcta proyección y agregación de líneas.
- **Regresiones / efectos colaterales:** Ninguno. El formato y contenido del DTO de salida (`FilaReporte`) se mantiene 100% idéntico.

## Parte 4 — Tope de descuento · commit `e778405`
- **Dónde lo puse y por qué:**
  - Se implementó en `src/MercadoVerde.Application/Services/PedidoService.cs:10, 60-70`, definiendo la constante pública `public const decimal TopeMaximoDescuentoCupon = 15.00m;`.
  - Esta regla pertenece a la capa de Aplicación / Dominio dentro del cálculo de cupones (`CrearPedido`). Al definirla como constante en el servicio, evitamos números mágicos y permitimos que sea fácilmente parametrizable y comprobable desde pruebas unitarias.
  - Para dejar constancia útil para soporte y auditoría, se inyectó de manera opcional `ILogger<PedidoService>? logger = null` en el constructor de `PedidoService`. Cuando un cupón supera los \$15.00, se emite un log informativo estructurado registrando el ID del cliente, el código del cupón, el descuento calculado y el descuento topado aplicado.
- **Cómo lo probaría:**
  - Se añadieron pruebas unitarias automatizadas en `tests/MercadoVerde.Application.UnitTests/FixesEsperadosTests.cs`:
    1. `Parte4_CuponSuperaTope15_SeAplicaTopeMaximo`: Verifica que un pedido de \$100 con cupón del 20% (\$20.00 de descuento teórico) tope el descuento exactamente en \$15.00 y recalcule la base imponible (\$85.00), el impuesto (\$11.05) y el total (\$96.05).
    2. `Parte4_CuponBajoTope_SeAplicaDescuentoCompleto`: Verifica que un cupón con descuento menor a \$15.00 (ej. 10% sobre \$100 = \$10.00) se aplique en su totalidad sin verse afectado por el tope.

## Parte 5 — Comunicación y cierre (gestión)

### TICK-201 — "Vendimos un monitor que no teníamos"

#### 1. RCA (Análisis de Causa Raíz) para el Equipo Técnico
- **Causa:** Condición de carrera de tipo TOCTOU (*Time-of-Check to Time-of-Use*) en `InventarioService.DescontarStock`. Al recibir solicitudes casi simultáneas, múltiples hilos leían en paralelo el mismo valor de stock en memoria antes de persistir, superando la validación y descontando inventario de forma no sincronizada, lo que derivaba en stocks negativos (`-1`).
- **Impacto:** Sobreventa de artículos durante picos de tráfico y campañas de marketing, generando desajustes de inventario, demoras logísticas e incumplimiento en entregas a clientes.
- **Corrección:** Se implementó exclusión mutua en `InventarioService` mediante un objeto de sincronización `lock` que encapsula la verificación, el descuento y la persistencia (`SaveChanges`) dentro de una sección crítica atómica.
- **Acción Preventiva:** Incorporar pruebas de carga y concurrencia automatizadas en el pipeline de integración continua para flujos críticos (inventario y pagos), y formalizar el uso de tokens de concurrencia optimista (`RowVersion` / `[Timestamp]`) a nivel de base de datos para soportar de forma nativa futuros despliegues en múltiples instancias/contenedores.

#### 2. Mensaje al Área de Negocio
> *"Hola equipo. Identificamos que durante momentos de alta concurrencia de compras, el sistema permitía procesar dos pedidos simultáneos para el último artículo en inventario, dejando el stock en números negativos. Hemos aplicado una corrección técnica para que las compras se procesen de forma estrictamente ordenada y el sistema rechace de inmediato cualquier venta cuando el inventario esté agotado. A partir de este momento no se generarán más ventas sin respaldo de stock físico."*

---

## Declaración de Herramientas y Recursos Utilizados

En cumplimiento con las directrices de la prueba técnica, se declaran los recursos, entornos, documentación y herramientas de asistencia empleados:

- **Entorno de Desarrollo y CLI:**
  - IDE: Visual Studio Code / Antigravity IDE (entorno Windows).
  - .NET 8 SDK CLI (`dotnet test`, `dotnet build`, `dotnet run`).
  - Git CLI para el control de versiones y commits atómicos por incidente.
  - Docker Compose para orquestación de contenedores (PostgreSQL y API).

- **Herramientas de Asistencia e Inteligencia Artificial:**
  - **Antigravity AI Coding Assistant:** Utilizado en modalidad *pair programming* para la navegación de logs de producción, exploración estática de código, formulación estructurada de hipótesis de causa raíz, asistencia en la redacción de casos de prueba unitaria en xUnit y documentación técnica.

- **Documentación Oficial y Referencias Técnicas Consultadas:**
  - **Microsoft Learn (.NET / C#):**
    - Sincronización de hilos y exclusión mutua mediante `lock statement`.
    - Buenas prácticas de inyección de dependencias y observabilidad con `ILogger<T>` opcional.
  - **Microsoft Learn (Entity Framework Core):**
    - Parametrización segura de consultas contra inyección de SQL (`FromSqlInterpolated`).
    - Optimización de consultas y erradicación del antipatrón N+1 mediante proyecciones directas (`Select`).
  - **xUnit & FluentAssertions:**
    - Aserciones fluidas para pruebas unitarias de servicios de dominio y persistencia.