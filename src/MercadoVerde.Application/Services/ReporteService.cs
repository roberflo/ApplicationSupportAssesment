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

    public List<FilaReporte> GenerarReporteVentas(DateTime desdeUtc, DateTime hastaUtc)
    {
        return (
            from p in _db.Pedidos
            where p.FechaUtc >= desdeUtc && p.FechaUtc <= hastaUtc
            join c in _db.Clientes on p.ClienteId equals c.Id into clientes
            from c in clientes.DefaultIfEmpty()
            select new FilaReporte
            {
                PedidoId = p.Id,
                Cliente = c != null ? c.Nombre : "(desconocido)",
                CantidadArticulos = _db.LineasPedido.Where(l => l.PedidoId == p.Id).Sum(l => l.Cantidad),
                Total = p.Total
            }).ToList();
    }
}
