using FluentValidation;
using Microsoft.Extensions.Logging;
using TruckFlow.Application.Exceptions;
using TruckFlow.Application.Interfaces;
using TruckFlow.Application.Relatorios;
using TruckFlow.Domain.Dto.CheckInQr;
using TruckFlow.Domain.Entities;
using TruckFlow.Domain.Enums;
using TruckFlowApi.Infra.Repositories.Interfaces;

namespace TruckFlow.Application.CheckInQr
{
    public class CheckInQrService : ICheckInQrService
    {
        internal static readonly TimeSpan JanelaCodigoCurtoPassado = TimeSpan.FromHours(12);
        internal static readonly TimeSpan JanelaCodigoCurtoFuturo = TimeSpan.FromHours(48);
        private readonly IAgendamentoRepositorio _repo;
        private readonly ICheckInQrTokenService _tokens;
        private readonly IValidator<CheckInQrLerDto> _lerValidator;
        private readonly CurrentUserGuard _guard;
        private readonly TimeProvider _relogio;
        private readonly ILogger<CheckInQrService> _logger;

        public CheckInQrService(
            IAgendamentoRepositorio repo,
            ICheckInQrTokenService tokens,
            IValidator<CheckInQrLerDto> lerValidator,
            CurrentUserGuard guard,
            TimeProvider relogio,
            ILogger<CheckInQrService> logger)
        {
            _repo = repo;
            _tokens = tokens;
            _lerValidator = lerValidator;
            _guard = guard;
            _relogio = relogio;
            _logger = logger;
        }

        public async Task<CheckInQrMotoristaResponseDto> ObterParaMotoristaAsync(
            Guid agendamentoId,
            CancellationToken token = default)
        {
            var usuarioId = _guard.GetUserId();

            var agendamento = await _repo.GetByIdAcrossTenants(agendamentoId, token);
            if (agendamento is null || agendamento.UsuarioId != usuarioId)
            {
                throw new NotFoundException("Agendamento não encontrado.");
            }

            agendamento.ValidarCheckInNaData(_relogio.GetUtcNow().UtcDateTime);

            var expiraEm = DateTime.SpecifyKind(agendamento.DataFim, DateTimeKind.Utc);

            return new CheckInQrMotoristaResponseDto
            {
                AgendamentoId = agendamento.Id,
                Token = _tokens.GerarToken(agendamento.Id, new DateTimeOffset(expiraEm)),
                CodigoCurto = _tokens.GerarCodigoCurto(agendamento.Id),
                ExpiraEm = expiraEm,
            };
        }

        public async Task<CheckInQrLeituraResponseDto> LerAsync(
            CheckInQrLerDto dto,
            CancellationToken token = default)
        {
            var validation = await _lerValidator.ValidateAsync(dto, token);
            if (!validation.IsValid)
            {
                throw new ValidationException(validation.Errors);
            }

            var empresaId = _guard.GetEmpresaId();
            var agora = _relogio.GetUtcNow().UtcDateTime;
            var codigo = dto.Codigo.Trim();

            Guid agendamentoId;
            string lidoPor;

            if (codigo.StartsWith(CheckInQrTokenService.Prefixo, StringComparison.Ordinal))
            {
                lidoPor = "Qr";
                var lido = _tokens.LerToken(codigo);

                switch (lido.Status)
                {
                    case QrTokenStatus.Invalido:
                        _logger.LogWarning("QR de check-in inválido ou adulterado lido na empresa {EmpresaId}.", empresaId);
                        throw new BusinessException("QR inválido. Peça ao motorista para abrir o ticket no app.");

                    case QrTokenStatus.Expirado:
                        throw new BusinessException("QR vencido: a janela deste agendamento já terminou.");
                }

                agendamentoId = lido.AgendamentoId;
            }
            else
            {
                lidoPor = "CodigoCurto";
                agendamentoId = await ResolverCodigoCurtoAsync(codigo, agora, token);
            }

            var agendamento = await _repo.ObterParaLeituraQrAsync(agendamentoId, token);
            if (agendamento is null)
            {
                _logger.LogWarning(
                    "QR de check-in de agendamento fora da empresa {EmpresaId} (ou removido): {AgendamentoId}.",
                    empresaId, agendamentoId);
                throw new NotFoundException("Agendamento não encontrado nesta empresa.");
            }

            agendamento.ValidarCheckInNaData(agora);

            _logger.LogInformation(
                "QR de check-in lido ({LidoPor}) para o agendamento {AgendamentoId} (empresa {EmpresaId}).",
                lidoPor, agendamento.Id, empresaId);

            return MapToResponse(agendamento, _tokens.GerarCodigoCurto(agendamento.Id), lidoPor, agora);
        }

        private async Task<Guid> ResolverCodigoCurtoAsync(
            string entrada,
            DateTime agora,
            CancellationToken token)
        {
            var normalizado = CheckInQrTokenService.NormalizarCodigoCurto(entrada)
                ?? throw new BusinessException(
                    "Código não reconhecido. Leia o QR ou digite o código de 8 caracteres do ticket.");

            var candidatos = await _repo.ListarIdsComReservaNoPeriodoAsync(
                agora - JanelaCodigoCurtoPassado,
                agora + JanelaCodigoCurtoFuturo,
                token);

            foreach (var id in candidatos)
            {
                if (string.Equals(_tokens.GerarCodigoCurto(id), normalizado, StringComparison.Ordinal))
                {
                    return id;
                }
            }

            throw new NotFoundException("Nenhum agendamento desta empresa com esse código.");
        }

        private static CheckInQrLeituraResponseDto MapToResponse(
            Agendamento a,
            string codigoCurto,
            string lidoPor,
            DateTime agoraUtc)
        {
            var minutosAteInicio = (int)Math.Round((a.DataInicio - agoraUtc).TotalMinutes);

            return new CheckInQrLeituraResponseDto
            {
                AgendamentoId = a.Id,
                Status = a.StatusAgendamento.ToString(),
                CodigoCurto = codigoCurto,
                LidoPor = lidoPor,
                MotoristaNome = a.Usuario?.Motorista?.NomeReal ?? a.Usuario?.UserName,
                MotoristaTelefone = a.Usuario?.Motorista?.Telefone,
                PlacaVeiculo = a.PlacaVeiculo ?? a.NotaFiscal?.PlacaVeiculo,
                TipoVeiculo = RelatorioDetalhadoCalculo.TipoVeiculoRotulo(a.TipoVeiculo),
                FornecedorNome = a.Fornecedor?.Nome ?? a.NotaFiscal?.Fornecedor?.Nome,
                Produto = a.Grade?.Produto?.Nome ?? a.Produto?.Nome,
                NotaFiscalNumero = a.NotaFiscal?.Numero,
                PesoCarga = a.VolumeCarga ?? a.NotaFiscal?.PesoBruto,
                LocalDescarga = a.LocalDescarga?.Nome,
                UnidadeEntrega = a.UnidadeEntrega?.Nome,
                DataInicio = a.DataInicio,
                DataFim = a.DataFim,
                SituacaoChegada = agoraUtc < a.DataInicio ? "Adiantado" : "NoHorario",
                MinutosAteInicio = minutosAteInicio,
            };
        }
    }
}
