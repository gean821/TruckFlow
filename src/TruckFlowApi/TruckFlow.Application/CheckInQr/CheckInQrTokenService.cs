using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using TruckFlow.Application.Interfaces;
using TruckFlow.Domain.Dto.CheckInQr;
using TruckFlow.Domain.Enums;

namespace TruckFlow.Application.CheckInQr
{
    public class CheckInQrTokenService : ICheckInQrTokenService
    {
        public const string Prefixo = "TF1.";
        private const int TamanhoPayload = 16 + 8;
        private const int TamanhoAssinatura = 16;
        private const string AlfabetoCrockford = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

        private static readonly byte[] DominioToken = Encoding.ASCII.GetBytes("truckflow:checkin-qr:token:v1|");
        private static readonly byte[] DominioCodigoCurto = Encoding.ASCII.GetBytes("truckflow:checkin-qr:curto:v1|");

        private readonly byte[] _chave;
        private readonly TimeProvider _relogio;

        public CheckInQrTokenService(IOptions<CheckInQrOptions> options, TimeProvider relogio)
        {
            var chave = options.Value.SecurityKey;
            if (string.IsNullOrWhiteSpace(chave) || chave.Length < CheckInQrOptions.TamanhoMinimoChave)
            {
                throw new InvalidOperationException(
                    $"CheckInQr:SecurityKey ausente ou com menos de {CheckInQrOptions.TamanhoMinimoChave} caracteres.");
            }

            _chave = Encoding.UTF8.GetBytes(chave);
            _relogio = relogio;
        }

        public string GerarToken(Guid agendamentoId, DateTimeOffset expiraEm)
        {
            Span<byte> payload = stackalloc byte[TamanhoPayload];
            agendamentoId.TryWriteBytes(payload[..16]);
            BinaryPrimitives.WriteInt64BigEndian(payload[16..], expiraEm.ToUnixTimeSeconds());

            var payloadB64 = Base64Url(payload);
            var assinatura = Assinar(payloadB64);

            return $"{Prefixo}{payloadB64}.{Base64Url(assinatura)}";
        }

        public string GerarCodigoCurto(Guid agendamentoId)
        {
            Span<byte> id = stackalloc byte[16];
            agendamentoId.TryWriteBytes(id);

            var mac = Hmac(DominioCodigoCurto, id);

            ulong bits = 0;
            for (var i = 0; i < 5; i++)
            {
                bits = (bits << 8) | mac[i];
            }

            var chars = new char[8];
            for (var i = 7; i >= 0; i--)
            {
                chars[i] = AlfabetoCrockford[(int)(bits & 0x1F)];
                bits >>= 5;
            }

            return $"{new string(chars, 0, 4)}-{new string(chars, 4, 4)}";
        }

        public QrTokenLido LerToken(string token)
        {
            if (string.IsNullOrWhiteSpace(token) || !token.StartsWith(Prefixo, StringComparison.Ordinal))
            {
                return QrTokenLido.Invalido;
            }

            var partes = token[Prefixo.Length..].Split('.');
            if (partes.Length != 2)
            {
                return QrTokenLido.Invalido;
            }

            var payload = DeBase64Url(partes[0]);
            var assinaturaRecebida = DeBase64Url(partes[1]);
            if (payload is null || payload.Length != TamanhoPayload
                || assinaturaRecebida is null || assinaturaRecebida.Length != TamanhoAssinatura)
            {
                return QrTokenLido.Invalido;
            }

            var assinaturaEsperada = Assinar(partes[0]);
            if (!CryptographicOperations.FixedTimeEquals(assinaturaEsperada, assinaturaRecebida))
            {
                return QrTokenLido.Invalido;
            }

            var agendamentoId = new Guid(payload.AsSpan(0, 16));
            var expiraEm = DateTimeOffset.FromUnixTimeSeconds(BinaryPrimitives.ReadInt64BigEndian(payload.AsSpan(16)));

            return expiraEm <= _relogio.GetUtcNow()
                ? new QrTokenLido(QrTokenStatus.Expirado, agendamentoId, expiraEm)
                : new QrTokenLido(QrTokenStatus.Valido, agendamentoId, expiraEm);
        }

        public static string? NormalizarCodigoCurto(string? entrada)
        {
            if (string.IsNullOrWhiteSpace(entrada))
            {
                return null;
            }

            var sb = new StringBuilder(8);
            foreach (var c in entrada.Trim().ToUpperInvariant())
            {
                if (c is '-' or ' ')
                {
                    continue;
                }

                var normalizado = c switch
                {
                    'O' => '0',
                    'I' or 'L' => '1',
                    _ => c
                };

                if (AlfabetoCrockford.IndexOf(normalizado) < 0)
                {
                    return null;
                }

                sb.Append(normalizado);
            }

            return sb.Length == 8 ? $"{sb.ToString(0, 4)}-{sb.ToString(4, 4)}" : null;
        }

        private byte[] Assinar(string payloadB64)
            => Hmac(DominioToken, Encoding.ASCII.GetBytes(payloadB64))[..TamanhoAssinatura];

        private byte[] Hmac(byte[] dominio, ReadOnlySpan<byte> dados)
        {
            var mensagem = new byte[dominio.Length + dados.Length];
            dominio.CopyTo(mensagem, 0);
            dados.CopyTo(mensagem.AsSpan(dominio.Length));
            return HMACSHA256.HashData(_chave, mensagem);
        }

        private static string Base64Url(ReadOnlySpan<byte> dados)
            => Convert.ToBase64String(dados).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        private static byte[]? DeBase64Url(string texto)
        {
            if (texto.Length == 0)
            {
                return null;
            }

            var b64 = texto.Replace('-', '+').Replace('_', '/');
            switch (b64.Length % 4)
            {
                case 2: b64 += "=="; break;
                case 3: b64 += "="; break;
                case 1: return null;
            }

            try
            {
                return Convert.FromBase64String(b64);
            }
            catch (FormatException)
            {
                return null;
            }
        }
    }
}
