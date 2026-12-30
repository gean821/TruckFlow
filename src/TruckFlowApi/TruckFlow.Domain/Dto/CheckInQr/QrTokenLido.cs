using TruckFlow.Domain.Enums;

namespace TruckFlow.Domain.Dto.CheckInQr
{
    public sealed record QrTokenLido(QrTokenStatus Status, Guid AgendamentoId, DateTimeOffset? ExpiraEm)
    {
        public static readonly QrTokenLido Invalido = new(QrTokenStatus.Invalido, Guid.Empty, null);
    }
}
