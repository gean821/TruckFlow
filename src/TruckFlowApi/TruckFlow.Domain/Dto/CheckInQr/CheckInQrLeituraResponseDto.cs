namespace TruckFlow.Domain.Dto.CheckInQr
{
    public sealed class CheckInQrLeituraResponseDto
    {
        public required Guid AgendamentoId { get; set; }
        public required string Status { get; set; }
        public required string CodigoCurto { get; set; }
        public required string LidoPor { get; set; }

        public string? MotoristaNome { get; set; }
        public string? MotoristaTelefone { get; set; }
        public string? PlacaVeiculo { get; set; }
        public string? TipoVeiculo { get; set; }
        public string? FornecedorNome { get; set; }
        public string? Produto { get; set; }
        public long? NotaFiscalNumero { get; set; }
        public decimal? PesoCarga { get; set; }
        public string? LocalDescarga { get; set; }
        public string? UnidadeEntrega { get; set; }

        public required DateTime DataInicio { get; set; }
        public required DateTime DataFim { get; set; }
        public required string SituacaoChegada { get; set; }
        public required int MinutosAteInicio { get; set; }
    }
}
