using System.Linq;
using MercadoVerde.Application.Abstractions;

namespace MercadoVerde.Application.Services;

public class InventarioService
{
    private readonly ITiendaDbContext _db;
    private readonly IProductoRepository _productos;

    public InventarioService(ITiendaDbContext db, IProductoRepository productos)
    {
        _db = db;
        _productos = productos;
    }

    public void DescontarStock(int productoId, int cantidad)
    {
        var producto = _db.Productos.FirstOrDefault(p => p.Id == productoId);
        if (producto == null)
            throw new InvalidOperationException($"Producto {productoId} no existe.");

        if (!_productos.IntentarDescontarStock(productoId, cantidad))
            throw new InvalidOperationException(
                $"Stock insuficiente para el producto {producto.Nombre}.");
    }
}
