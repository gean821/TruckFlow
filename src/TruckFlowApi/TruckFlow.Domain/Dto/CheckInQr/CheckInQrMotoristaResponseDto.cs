namespace TruckFlow.Domain.Dto.CheckInQr
{
    public sealed class CheckInQrMotoristaResponseDto
    {
        public required Guid AgendamentoId { get; set; }
        public required string Token { get; set; }
        public required string CodigoCurto { get; set; }
        public required DateTime ExpiraEm { get; set; }
    }
}
