using TruckFlow.Domain.Dto.CheckInQr;

namespace TruckFlow.Application.Interfaces
{
    public interface ICheckInQrService
    {
        Task<CheckInQrMotoristaResponseDto> ObterParaMotoristaAsync(Guid agendamentoId, CancellationToken token = default);

        Task<CheckInQrLeituraResponseDto> LerAsync(CheckInQrLerDto dto, CancellationToken token = default);
    }
}
