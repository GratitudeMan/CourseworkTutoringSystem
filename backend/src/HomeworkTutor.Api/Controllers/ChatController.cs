using HomeworkTutor.Api.Auth;
using HomeworkTutor.Application.Auth;
using HomeworkTutor.Application.Chat;
using Microsoft.AspNetCore.Mvc;

namespace HomeworkTutor.Api.Controllers;

[ApiController]
[Route("api/v1/chat")]
public class ChatController(IChatService chatService, ICurrentUser currentUser) : ControllerBase
{
    [HttpPost("sessions")]
    [ProducesResponseType(typeof(ChatSessionDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<ChatSessionDto>> Create(
        [FromBody] CreateChatSessionRequest request,
        CancellationToken ct)
    {
        if (currentUser.EnsureStudent(out var studentId) is { } err) return err;
        try
        {
            return Ok(await chatService.CreateSessionAsync(studentId, request, ct));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpGet("sessions/{id:long}")]
    [ProducesResponseType(typeof(ChatSessionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ChatSessionDto>> Get(long id, CancellationToken ct)
    {
        if (currentUser.EnsureStudent(out var studentId) is { } err) return err;
        var s = await chatService.GetSessionAsync(studentId, id, ct);
        return s is null ? NotFound() : Ok(s);
    }

    [HttpPost("sessions/{id:long}/messages")]
    [ProducesResponseType(typeof(SendChatMessageResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<SendChatMessageResponse>> SendText(
        long id,
        [FromBody] SendChatMessageRequest request,
        CancellationToken ct)
    {
        if (currentUser.EnsureStudent(out var studentId) is { } err) return err;
        try
        {
            var r = await chatService.SendTextAsync(studentId, id, request, ct);
            return r is null ? NotFound() : Ok(r);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpPost("sessions/{id:long}/messages/voice")]
    [RequestSizeLimit(8 * 1024 * 1024)]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(SendChatMessageResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<SendChatMessageResponse>> SendVoice(
        long id,
        IFormFile file,
        [FromForm] string? transcript,
        CancellationToken ct)
    {
        if (currentUser.EnsureStudent(out var studentId) is { } err) return err;
        if (file is null || file.Length == 0)
            return BadRequest("Empty audio");

        try
        {
            await using var stream = file.OpenReadStream();
            var r = await chatService.SendVoiceAsync(
                studentId,
                id,
                stream,
                file.FileName,
                file.ContentType ?? "application/octet-stream",
                transcript,
                ct);
            return r is null ? NotFound() : Ok(r);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpPost("sessions/{id:long}/close")]
    [ProducesResponseType(typeof(ChatSessionDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<ChatSessionDto>> Close(long id, CancellationToken ct)
    {
        if (currentUser.EnsureStudent(out var studentId) is { } err) return err;
        var s = await chatService.CloseAsync(studentId, id, ct);
        return s is null ? NotFound() : Ok(s);
    }
}
