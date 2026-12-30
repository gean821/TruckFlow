using TruckFlow.Domain.Dto.CheckInQr;

namespace TruckFlow.Application.Interfaces
{
    public interface ICheckInQrTokenService
    {
        string GerarToken(Guid agendamentoId, DateTimeOffset expiraEm);

        string GerarCodigoCurto(Guid agendamentoId);

        QrTokenLido LerToken(string token);
    }
}
