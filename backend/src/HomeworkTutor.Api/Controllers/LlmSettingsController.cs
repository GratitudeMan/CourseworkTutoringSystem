using HomeworkTutor.Application.Auth;
using HomeworkTutor.Application.Llm;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HomeworkTutor.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/llm-settings")]
public class LlmSettingsController(IUserLlmSettingsService settings, ICurrentUser currentUser) : ControllerBase
{
    [HttpGet("providers")]
    [ProducesResponseType(typeof(IReadOnlyList<LlmProviderInfoDto>), StatusCodes.Status200OK)]
    public ActionResult<IReadOnlyList<LlmProviderInfoDto>> Providers() =>
        Ok(settings.ListProviders());

    [HttpGet]
    [ProducesResponseType(typeof(UserLlmSettingsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult<UserLlmSettingsDto>> Get(CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId <= 0)
            return Unauthorized();
        var dto = await settings.GetAsync(currentUser.UserId, ct);
        return dto is null ? NoContent() : Ok(dto);
    }

    [HttpPut]
    [ProducesResponseType(typeof(UserLlmSettingsDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<UserLlmSettingsDto>> Upsert(
        [FromBody] UpsertUserLlmSettingsRequest request,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId <= 0)
            return Unauthorized();
        try
        {
            return Ok(await settings.UpsertAsync(currentUser.UserId, request, ct));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpDelete]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId <= 0)
            return Unauthorized();
        await settings.DeleteAsync(currentUser.UserId, ct);
        return NoContent();
    }

    [HttpPost("test")]
    [ProducesResponseType(typeof(LlmConnectionTestResult), StatusCodes.Status200OK)]
    public async Task<ActionResult<LlmConnectionTestResult>> Test(
        [FromBody] TestUserLlmSettingsRequest? request,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId <= 0)
            return Unauthorized();
        return Ok(await settings.TestAsync(currentUser.UserId, request, ct));
    }
}
