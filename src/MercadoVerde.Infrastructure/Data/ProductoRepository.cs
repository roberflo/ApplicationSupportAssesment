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
    public List<Producto> BuscarPorNombre(string termino)
    {
        // Normaliza el término recibido para evitar errores si viene null
        // y para realizar la búsqueda sin distinguir mayúsculas/minúsculas.
        termino = termino?.ToLower() ?? string.Empty;

        // Consulta productos activos cuyo nombre contenga el término buscado.
        return _db.Productos
            .Where(p => p.Activo &&
                        p.Nombre.ToLower().Contains(termino))
            .ToList();
    }
    public Producto? ObtenerPorId(int id) => _db.Productos.FirstOrDefault(p => p.Id == id);
}
