using HomeworkTutor.Api.Auth;
using HomeworkTutor.Application.Auth;
using HomeworkTutor.Application.Homework;
using Microsoft.AspNetCore.Mvc;

namespace HomeworkTutor.Api.Controllers;

[ApiController]
[Route("api/v1/questions")]
public class QuestionsController(IQuestionService questionService, ICurrentUser currentUser) : ControllerBase
{
    [HttpGet("{id:long}")]
    [ProducesResponseType(typeof(QuestionResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<QuestionResultDto>> Get(long id, CancellationToken ct)
    {
        if (currentUser.EnsureStudent(out var studentId) is { } err) return err;
        var result = await questionService.GetAsync(id, studentId, ct);
        if (result is null) return NotFound();
        return Ok(result);
    }

    [HttpGet("{id:long}/diagnosis")]
    [ProducesResponseType(typeof(DiagnosisDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DiagnosisDto>> GetDiagnosis(long id, CancellationToken ct)
    {
        if (currentUser.EnsureStudent(out var studentId) is { } err) return err;
        var result = await questionService.GetAsync(id, studentId, ct);
        if (result?.Diagnosis is null) return NotFound();
        return Ok(result.Diagnosis);
    }

    [HttpPut("{id:long}/confirm")]
    [ProducesResponseType(typeof(ConfirmQuestionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ConfirmQuestionResponse>> Confirm(
        long id,
        [FromBody] ConfirmQuestionRequest request,
        CancellationToken ct)
    {
        if (currentUser.EnsureStudent(out var studentId) is { } err) return err;
        var result = await questionService.ConfirmAsync(id, studentId, request, ct);
        if (result is null) return NotFound();
        return Ok(result);
    }
}
