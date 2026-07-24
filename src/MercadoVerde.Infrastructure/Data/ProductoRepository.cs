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
    // public List<Producto> BuscarPorNombre(string termino)
    // {
    //     // Se arma la consulta SQL concatenando el texto recibido del usuario.
    //     // (Búsqueda sin distinguir mayúsculas/minúsculas, como el catálogo público.)
    //     var sql = "SELECT * FROM \"Productos\" WHERE \"Activo\" = true AND LOWER(\"Nombre\") LIKE '%" + termino.ToLower() + "%'";
    //     return _db.Productos.FromSqlRaw(sql).ToList();
    // }
public List<Producto> BuscarPorNombre(string termino)
{
    termino = termino?.ToLower() ?? string.Empty;

    return _db.Productos
        .FromSqlInterpolated(
            $@"SELECT * FROM ""Productos""
               WHERE ""Activo"" = true
               AND LOWER(""Nombre"") LIKE {"%" + termino + "%"}")
        .ToList();
}
    public Producto? ObtenerPorId(int id) => _db.Productos.FirstOrDefault(p => p.Id == id);
}
