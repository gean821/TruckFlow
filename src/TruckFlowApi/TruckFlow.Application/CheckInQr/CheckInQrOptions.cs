namespace TruckFlow.Application.CheckInQr
{
    public sealed class CheckInQrOptions
    {
        public const string SectionName = "CheckInQr";

        public string SecurityKey { get; set; } = string.Empty;

        public const int TamanhoMinimoChave = 32;
    }
}
