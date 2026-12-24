using ElectrostoreAPI.Dto;
using ElectrostoreAPI.Extensions;
using ElectrostoreAPI.Services.LedstoreFirmwareService;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Swashbuckle.AspNetCore.Annotations;

namespace ElectrostoreAPI.Controllers
{
    [ApiController]
    [Route("api/ledstore/firmware")]
    public class LedstoreFirmwareController : ControllerBase
    {
        private readonly ILedstoreFirmwareService _firmwareService;

        public LedstoreFirmwareController(ILedstoreFirmwareService firmwareService)
        {
            _firmwareService = firmwareService;
        }

        [HttpGet]
        [Authorize(Policy = "AccessToken")]
        public async Task<ActionResult<PaginatedResponseDto<ReadLedstoreFirmwareDto>>> GetFirmwares([FromQuery] int limit = 100, [FromQuery] int offset = 0,
        [FromQuery, SwaggerParameter(Description = "(Optional) RSQL string to filter results. Example: 'platform_ledstore_firmware==esp32'.")] string? filter = null,
        [FromQuery, SwaggerParameter(Description = "(Optional) Sort string to order results. Example: 'version_ledstore_firmware,asc' or 'created_at,desc'.")] string? sort = null)
        {
            var rsqlDto = ParserExtensions.ParseFilter(filter ?? string.Empty);
            var sortDto = ParserExtensions.ParseSort(sort ?? string.Empty);
            var firmwares = await _firmwareService.GetFirmwares(limit, offset, rsqlDto, sortDto);
            return Ok(firmwares);
        }

        [HttpGet("{id_ledstore_firmware}")]
        [Authorize(Policy = "AccessToken")]
        public async Task<ActionResult<ReadLedstoreFirmwareDto>> GetFirmwareById([FromRoute] int id_ledstore_firmware)
        {
            var firmware = await _firmwareService.GetFirmwareById(id_ledstore_firmware);
            return Ok(firmware);
        }

        [HttpGet("{id_ledstore_firmware}/download")]
        [Authorize(Policy = "AccessToken")]
        public async Task<ActionResult> DownloadFirmware([FromRoute] int id_ledstore_firmware)
        {
            var (file, downloadName) = await _firmwareService.DownloadFirmware(id_ledstore_firmware);
            return File(file.file_stream!, file.mime_type, downloadName);
        }

        [HttpGet("{id_ledstore_firmware}/ota")]
        [AllowAnonymous]
        public async Task<ActionResult> DownloadFirmwareForUpdate([FromRoute] int id_ledstore_firmware,
        [FromQuery, SwaggerParameter(Description = "Id of the store that is updating.")] int store,
        [FromQuery, SwaggerParameter(Description = "One-time download code received in the MQTT update command.")] string code)
        {
            var (file, downloadName) = await _firmwareService.DownloadFirmwareForUpdate(id_ledstore_firmware, store, code);
            // The code is in the URL: make sure no proxy or browser keeps a copy.
            Response.Headers.CacheControl = "no-store";
            // Ranges: an ESP8266 downloads in small pieces to fit its TLS buffer in RAM.
            return File(file.file_stream!, file.mime_type, downloadName, enableRangeProcessing: true);
        }

        [HttpPost]
        [Authorize(Policy = "AccessToken")]
        public async Task<ActionResult<ReadLedstoreFirmwareDto>> CreateFirmware([FromForm] CreateLedstoreFirmwareDto firmwareDto)
        {
            var firmware = await _firmwareService.CreateFirmware(firmwareDto);
            return CreatedAtAction(nameof(GetFirmwareById), new { id_ledstore_firmware = firmware.id_ledstore_firmware }, firmware);
        }

        [HttpDelete("{id_ledstore_firmware}")]
        [Authorize(Policy = "AccessToken")]
        public async Task<ActionResult> DeleteFirmware([FromRoute] int id_ledstore_firmware)
        {
            await _firmwareService.DeleteFirmware(id_ledstore_firmware);
            return NoContent();
        }
    }
}
