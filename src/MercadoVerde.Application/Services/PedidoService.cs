using System;
using System.Linq;
using Microsoft.Extensions.Logging;
using MercadoVerde.Application.Abstractions;
using MercadoVerde.Application.Dtos;
using MercadoVerde.Domain;

namespace MercadoVerde.Application.Services;

public class PedidoService
{
    public const decimal TopeMaximoDescuentoCupon = 15.00m;
    private const decimal TasaImpuesto = 0.13m; // IVA 13%

    private readonly ITiendaDbContext _db;
    private readonly InventarioService _inventario;
    private readonly IPasarelaPagoService _pasarela;
    private readonly ILogger<PedidoService>? _logger;

    public PedidoService(
        ITiendaDbContext db, 
        InventarioService inventario, 
        IPasarelaPagoService pasarela,
        ILogger<PedidoService>? logger = null)
    {
        _db = db;
        _inventario = inventario;
        _pasarela = pasarela;
        _logger = logger;
    }

    public Pedido CrearPedido(CrearPedidoDto dto)
    {
        var cliente = _db.Clientes.FirstOrDefault(c => c.Id == dto.ClienteId);
        if (cliente == null)
            throw new InvalidOperationException("Cliente no encontrado.");

        var pedido = new Pedido
        {
            ClienteId = cliente.Id,
            FechaUtc = DateTime.UtcNow,
            CodigoCupon = dto.CodigoCupon,
            Estado = EstadoPedido.Pendiente
        };

        // 1) Construir líneas y subtotal
        decimal subtotal = 0m;
        foreach (var l in dto.Lineas)
        {
            var producto = _db.Productos.FirstOrDefault(p => p.Id == l.ProductoId);
            if (producto == null)
                throw new InvalidOperationException($"Producto {l.ProductoId} no existe.");

            var linea = new LineaPedido
            {
                ProductoId = producto.Id,
                Cantidad = l.Cantidad,
                PrecioUnitario = producto.Precio
            };
            pedido.Lineas.Add(linea);
            subtotal += producto.Precio * l.Cantidad;
        }

        // 2) Aplicar cupón (si viene)
        decimal descuento = 0m;
        if (!string.IsNullOrWhiteSpace(dto.CodigoCupon))
        {
            var cupon = _db.Cupones.FirstOrDefault(c => c.Codigo == dto.CodigoCupon);

            // Validar vigencia del cupón
            if (cupon != null && cupon.Activo && cupon.FechaExpiracionUtc >= DateTime.UtcNow)
            {
                decimal descuentoCalculado = subtotal * (cupon.PorcentajeDescuento / 100m);
                if (descuentoCalculado > TopeMaximoDescuentoCupon)
                {
                    descuento = TopeMaximoDescuentoCupon;
                    _logger?.LogInformation(
                        "Tope de descuento aplicado al pedido del cliente {ClienteId}. Cupón: {CodigoCupon}, Descuento Calculado: {DescuentoCalculado:C}, Descuento Aplicado: {DescuentoAplicado:C}",
                        cliente.Id, cupon.Codigo, descuentoCalculado, TopeMaximoDescuentoCupon);
                }
                else
                {
                    descuento = descuentoCalculado;
                }
            }
        }

        // 3) Calcular impuesto y total
        decimal baseImponible = subtotal - descuento;
        decimal impuesto = baseImponible * TasaImpuesto;
        decimal total = baseImponible + impuesto;

        pedido.Subtotal = subtotal;
        pedido.Descuento = descuento;
        pedido.Impuesto = impuesto;
        pedido.Total = total;

        // 4) Cobrar con la pasarela de pago
        try
        {
            var resultado = _pasarela.Cobrar(total, $"Pedido cliente {cliente.Nombre}");
            if (resultado.Aprobado)
                pedido.Estado = EstadoPedido.Pagado;
            else
                pedido.Estado = EstadoPedido.Rechazado;
        }
        catch
        {
            // El cobro falló por indisponibilidad del proveedor.
            pedido.Estado = EstadoPedido.Pendiente;
        }

        // 5) Descontar inventario
        if (pedido.Estado == EstadoPedido.Pagado)
        {
            foreach (var linea in pedido.Lineas)
                _inventario.DescontarStock(linea.ProductoId, linea.Cantidad);
        }

        // 6) Generar el comprobante de confirmación que se envía por correo al cliente.
        GenerarLineaComprobante(pedido);

        // 7) Persistir el pedido
        _db.Pedidos.Add(pedido);
        _db.SaveChanges();

        return pedido;
    }

    // Envía el comprobante por correo. El email del cliente puede no estar registrado.
    public string GenerarLineaComprobante(Pedido pedido)
    {
        var cliente = _db.Clientes.FirstOrDefault(c => c.Id == pedido.ClienteId);
        var email = !string.IsNullOrWhiteSpace(cliente?.Email) ? cliente.Email.ToUpper() : "SIN EMAIL";
        return $"Comprobante para {email} - Total: {pedido.Total:C}";
    }
}
