using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TruckFlow.Application.Interfaces;
using TruckFlow.Domain.Dto.Agendamento;
using TruckFlow.Domain.Dto.CheckInQr;
using TruckFlow.Domain.Entities;
namespace TruckFlow.Controllers
{
    [ApiController]
    [Route("v1/[Controller]")]
    [Authorize(Roles = RoleGroups.CanManageGrade)]
    public sealed class AgendamentoAdminController : ControllerBase
    {
        private readonly IAgendamentoAdminService _service;
        private readonly ICheckInQrService _checkInQr;

        public AgendamentoAdminController(IAgendamentoAdminService service, ICheckInQrService checkInQr)
        {
            _service = service;
            _checkInQr = checkInQr;
        }

        [HttpPost]
        public async Task<IActionResult> AddAgendamento(
            [FromBody] AgendamentoAdminCreateDto dto,
            CancellationToken token)
        {
            var agendamentoCriado = await _service.CreateAvulso(dto, token);
            return Ok(agendamentoCriado);
        }

        [HttpGet("{id}")]
        [Authorize(Roles = RoleGroups.CanViewSchedule)]
        public async Task<IActionResult> GetById(
            [FromRoute] Guid id,
            CancellationToken token)
        {
            var agendamento = await _service.GetById(id, token);
            return Ok(agendamento);
        }

        [HttpGet]
        [Authorize(Roles = RoleGroups.CanViewSchedule)]
        public async Task<IActionResult> GetByFilters
            (
                [FromQuery] AgendamentoFilterDto filtros,
                CancellationToken cancellationToken
            )
        {
            var result = await _service.GetByFiltros(filtros, cancellationToken);
            return Ok(result);
        }


        [HttpPatch("{agendamentoId}/check-in")]
        [Authorize(Roles = RoleGroups.CanCheckIn)]
        public async Task<IActionResult> CheckIn([FromRoute] Guid agendamentoId, CancellationToken token = default)
        {
            await _service.RegistrarChegadaAsync(agendamentoId, token);
            return NoContent();
        }

        [HttpPost("check-in/qr/ler")]
        [Authorize(Roles = RoleGroups.CanCheckIn)]
        [ProducesResponseType(typeof(CheckInQrLeituraResponseDto), 200)]
        public async Task<IActionResult> LerQrCheckIn(
            [FromBody] CheckInQrLerDto dto,
            CancellationToken token = default)
        {
            var leitura = await _checkInQr.LerAsync(dto, token);
            return Ok(leitura);
        }

        [HttpPatch("{agendamentoId}/check-out")]
        [Authorize(Roles = RoleGroups.CanCheckIn)]
        public async Task<IActionResult> CheckOut([FromRoute] Guid agendamentoId, CancellationToken token = default)
        {
            await _service.FinalizarOperacao(agendamentoId, token);
            return NoContent();
        }

        [HttpPatch("{agendamentoId}/cancelar")]
        public async Task<IActionResult> CancelarAgendamento([FromRoute] Guid agendamentoId, CancellationToken token = default)
        {
            await _service.CancelarAgendamento(agendamentoId, token);
            return NoContent();
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> UpdateAgendamento(
            [FromRoute] Guid id,
            [FromBody] AgendamentoAdminUpdateDto dto
            )
        {
            var agendamento = await _service.Update(id, dto);

            if (agendamento == null)
            {
                return NotFound();
            }

            return Ok(agendamento);
        }

        [HttpPost("{id}/finalizar")]
        public async Task<IActionResult> Finalizar
            (
                Guid id,
                [FromBody] decimal quantidadeRecebida,
                CancellationToken token = default
            )
        {
            await _service.FinalizarAgendamento(id, quantidadeRecebida, token);
            return NoContent();
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> DeleteAgendamento(
          [FromRoute] Guid id,
          CancellationToken token = default
          )
        {
            await _service.Delete(id, token);
            return NoContent();
        }
    }
}
