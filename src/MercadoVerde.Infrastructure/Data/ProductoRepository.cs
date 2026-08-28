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
        // Búsqueda por nombre sin distinguir mayúsculas y minúsculas.
        // El término se envía parametrizado para evitar concatenarlo directamente al SQL.
        var patron = $"%{termino.ToLower()}%";

        return _db.Productos
            .FromSqlInterpolated(
                $"SELECT * FROM \"Productos\" WHERE \"Activo\" = true AND LOWER(\"Nombre\") LIKE {patron}")
            .ToList();
    }

    public Producto? ObtenerPorId(int id) => _db.Productos.FirstOrDefault(p => p.Id == id);
}
