using ElectrostoreAPI.Dto;
using ElectrostoreAPI.Extensions;
using ElectrostoreAPI.Services.StoreService;
using ElectrostoreAPI.Services.StoreUpdateService;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Swashbuckle.AspNetCore.Annotations;

namespace ElectrostoreAPI.Controllers
{
    [ApiController]
    [Route("api/store")]
    public class StoresController : ControllerBase
    {
        private readonly IStoreService _storeService;
        private readonly IStoreUpdateService _storeUpdateService;
        private readonly IConfiguration _configuration;

        public StoresController(IStoreService storeService, IStoreUpdateService storeUpdateService, IConfiguration configuration)
        {
            _storeService = storeService;
            _storeUpdateService = storeUpdateService;
            _configuration = configuration;
        }

        [HttpGet]
        [Authorize(Policy = "AccessToken")]
        public async Task<ActionResult<PaginatedResponseDto<ReadExtendedStoreDto>>> GetStores([FromQuery] int limit = 100, [FromQuery] int offset = 0,
        [FromQuery, SwaggerParameter(Description = "(Optional) Fields to expand. Possible values: 'boxs', 'leds', 'stores_tags', 'zone'. Multiple values can be specified by separating them with ','.")] List<string>? expand = null,
        [FromQuery, SwaggerParameter(Description = "(Optional) RSQL string to filter results. Example: 'name_store=like=example'.")] string? filter = null,
        [FromQuery, SwaggerParameter(Description = "(Optional) Sort string to order results. Example: 'name_store,asc' or 'name_store,desc'.")] string? sort = null)
        {
            var rsqlDto = ParserExtensions.ParseFilter(filter ?? string.Empty);
            var sortDto = ParserExtensions.ParseSort(sort ?? string.Empty);
            var stores = await _storeService.GetStores(limit, offset, rsqlDto, sortDto, expand);
            return Ok(stores);
        }

        [HttpGet("{id_store}")]
        [Authorize(Policy = "AccessToken")]
        public async Task<ActionResult<ReadExtendedStoreDto>> GetStoreById([FromRoute] int id_store,
        [FromQuery, SwaggerParameter(Description = "(Optional) Fields to expand. Possible values: 'boxs', 'leds', 'stores_tags'. Multiple values can be specified by separating them with ','.")] List<string>? expand = null)
        {
            var store = await _storeService.GetStoreById(id_store, expand);
            return Ok(store);
        }

        [HttpPost]
        [Authorize(Policy = "AccessToken")]
        public async Task<ActionResult<ReadStoreDto>> CreateStore([FromBody] CreateStoreDto store)
        {
            var newStore = await _storeService.CreateStore(store);
            return CreatedAtAction(nameof(GetStoreById), new { id_store = newStore.id_store }, newStore);
        }

        [HttpPut("{id_store}")]
        [Authorize(Policy = "AccessToken")]
        public async Task<ActionResult<ReadStoreDto>> UpdateStore([FromRoute] int id_store, [FromBody] UpdateStoreDto store)
        {
            var storeToUpdate = await _storeService.UpdateStore(id_store, store);
            return Ok(storeToUpdate);
        }

        [HttpDelete("{id_store}")]
        [Authorize(Policy = "AccessToken")]
        public async Task<ActionResult> DeleteStore([FromRoute] int id_store)
        {
            await _storeService.DeleteStore(id_store);
            return NoContent();
        }

        [HttpPost("complete")]
        [Authorize(Policy = "AccessToken")]
        public async Task<ActionResult<ReadStoreCompleteDto>> CreateStoreComplete([FromBody] CreateStoreCompleteDto store)
        {
            var newStore = await _storeService.CreateStoreComplete(store);
            return CreatedAtAction(nameof(GetStoreById), new { id_store = newStore.store.id_store }, newStore);
        }

        [HttpPut("{id_store}/complete")]
        [Authorize(Policy = "AccessToken")]
        public async Task<ActionResult<ReadStoreCompleteDto>> UpdateStoreComplete([FromRoute] int id_store, [FromBody] UpdateStoreCompleteDto store)
        {
            var storeToUpdate = await _storeService.UpdateStoreComplete(id_store, store);
            return Ok(storeToUpdate);
        }
        [HttpPost("{id_store}/update")]
        [Authorize(Policy = "AccessToken")]
        public async Task<ActionResult<ReadStoreUpdateDto>> UpdateStoreFirmware([FromRoute] int id_store, [FromBody] RequestStoreUpdateDto updateDto)
        {
            var baseUrl = _configuration.GetValue<string>("Ledstore:PublicApiUrl");
            if (string.IsNullOrWhiteSpace(baseUrl))
            {
                baseUrl = $"{Request.Scheme}://{Request.Host}{Request.PathBase}";
            }
            var update = await _storeUpdateService.RequestStoreUpdate(id_store, updateDto, baseUrl);
            return Accepted(update);
        }
    }
}
