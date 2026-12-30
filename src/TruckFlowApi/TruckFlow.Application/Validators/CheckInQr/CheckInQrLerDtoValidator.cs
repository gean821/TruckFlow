using FluentValidation;
using TruckFlow.Domain.Dto.CheckInQr;

namespace TruckFlow.Application.Validators.CheckInQr
{
    public sealed class CheckInQrLerDtoValidator : AbstractValidator<CheckInQrLerDto>
    {
        public CheckInQrLerDtoValidator()
        {
            RuleFor(x => x.Codigo)
                .NotEmpty().WithMessage("Informe o QR ou o código do ticket.")
                .MaximumLength(200).WithMessage("Código grande demais para ser um QR de check-in.");
        }
    }
}
