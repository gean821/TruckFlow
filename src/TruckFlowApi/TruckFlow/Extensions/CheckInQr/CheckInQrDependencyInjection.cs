using System.Security.Cryptography;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using TruckFlow.Application.CheckInQr;
using TruckFlow.Application.Interfaces;
using TruckFlow.Application.Validators.CheckInQr;
using TruckFlow.Domain.Dto.CheckInQr;

namespace TruckFlow.Extensions.CheckInQr
{
    public static class CheckInQrDependencyInjection
    {
        public static IServiceCollection AddCheckInQr(
            this IServiceCollection services,
            IConfiguration configuration,
            IHostEnvironment environment)
        {
            services.AddOptions<CheckInQrOptions>()
                .Bind(configuration.GetSection(CheckInQrOptions.SectionName))
                .PostConfigure(options =>
                {
                    if (string.IsNullOrWhiteSpace(options.SecurityKey) && environment.IsDevelopment())
                    {
                        options.SecurityKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
                    }
                })
                .Validate(
                    o => !string.IsNullOrWhiteSpace(o.SecurityKey) && o.SecurityKey.Length >= CheckInQrOptions.TamanhoMinimoChave,
                    $"CheckInQr:SecurityKey é obrigatória e precisa de pelo menos {CheckInQrOptions.TamanhoMinimoChave} caracteres.")
                .Validate(
                    o => !string.Equals(o.SecurityKey, configuration["JwtOptions:SecurityKey"], StringComparison.Ordinal),
                    "CheckInQr:SecurityKey precisa ser diferente de JwtOptions:SecurityKey.")
                .ValidateOnStart();

            services.TryAddSingleton(TimeProvider.System);
            services.AddSingleton<ICheckInQrTokenService, CheckInQrTokenService>();
            services.AddTransient<IValidator<CheckInQrLerDto>, CheckInQrLerDtoValidator>();
            services.AddTransient<ICheckInQrService, CheckInQrService>();

            return services;
        }
    }
}
