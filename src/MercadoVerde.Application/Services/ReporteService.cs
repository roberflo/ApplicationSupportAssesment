using System.Linq;
using MercadoVerde.Application.Abstractions;

namespace MercadoVerde.Application.Services;

public class ReporteService
{
    private readonly ITiendaDbContext _db;

    public ReporteService(ITiendaDbContext db)
    {
        _db = db;
    }

    public class FilaReporte
    {
        public int PedidoId { get; set; }
        public string Cliente { get; set; } = string.Empty;
        public int CantidadArticulos { get; set; }
        public decimal Total { get; set; }
    }

    // Genera el reporte de ventas de un rango de fechas.
    // En producción la tabla Pedidos tiene una gran cantidad de filas.
    public List<FilaReporte> GenerarReporteVentas(DateTime desdeUtc, DateTime hastaUtc)
    {
        return _db.Pedidos
            .Where(p => p.FechaUtc >= desdeUtc && p.FechaUtc <= hastaUtc)
            .Select(p => new FilaReporte
            {
                PedidoId = p.Id,

                Cliente = _db.Clientes
                    .Where(c => c.Id == p.ClienteId)
                    .Select(c => c.Nombre)
                    .FirstOrDefault() ?? "(desconocido)",

                CantidadArticulos = _db.LineasPedido
                    .Where(l => l.PedidoId == p.Id)
                    .Sum(l => (int?)l.Cantidad) ?? 0,

                Total = p.Total
            })
            .ToList();
    }
}
