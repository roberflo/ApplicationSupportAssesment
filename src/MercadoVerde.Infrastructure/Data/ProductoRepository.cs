using System.Linq;
using Microsoft.EntityFrameworkCore;
using MercadoVerde.Application.Abstractions;
using MercadoVerde.Domain;

namespace MercadoVerde.Infrastructure.Data;

public class ProductoRepository : IProductoRepository
{
    private readonly TiendaDbContext _db;

    public ProductoRepository(TiendaDbContext db)
    {
        _db = db;
    }

    // Búsqueda de productos por nombre para el catálogo público.
    // El término de búsqueda llega directamente desde la query string del usuario.
    public List<Producto> BuscarPorNombre(string termino)
    {
        if (string.IsNullOrWhiteSpace(termino))
            return new List<Producto>();

        var pattern = termino.ToLower();
        return _db.Productos
            .Where(p => p.Activo && p.Nombre.ToLower().Contains(pattern))
            .ToList();
    }

    public Producto? ObtenerPorId(int id) => _db.Productos.FirstOrDefault(p => p.Id == id);

    public bool IntentarDescontarStock(int productoId, int cantidad)
    {
        if (!_db.Database.IsRelational())
        {
            var producto = _db.Productos.FirstOrDefault(p => p.Id == productoId);
            if (producto == null || producto.Stock < cantidad)
                return false;

            producto.Stock -= cantidad;
            _db.SaveChanges();
            return true;
        }

        var filas = _db.Productos
            .Where(p => p.Id == productoId && p.Stock >= cantidad)
            .ExecuteUpdate(setters => setters.SetProperty(p => p.Stock, p => p.Stock - cantidad));

        return filas > 0;
    }
}
