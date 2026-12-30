using HomeworkTutor.Api.Auth;
using HomeworkTutor.Application.Auth;
using HomeworkTutor.Application.Homework;
using Microsoft.AspNetCore.Mvc;

namespace HomeworkTutor.Api.Controllers;

[ApiController]
[Route("api/v1/wrong-questions")]
public class WrongQuestionsController(IWrongQuestionService wrongQuestionService, ICurrentUser currentUser)
    : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(WrongQuestionListResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<WrongQuestionListResponse>> List(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] byte? reviewStatus = null,
        [FromQuery] string? subject = null,
        [FromQuery] byte? questionType = null,
        CancellationToken ct = default)
    {
        if (currentUser.EnsureStudent(out var studentId) is { } err) return err;
        var result = await wrongQuestionService.ListAsync(
            studentId, page, pageSize, reviewStatus, subject, questionType, ct);
        return Ok(result);
    }

    [HttpGet("{id:long}")]
    [ProducesResponseType(typeof(WrongQuestionDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<WrongQuestionDetailResponse>> GetDetail(long id, CancellationToken ct)
    {
        if (currentUser.EnsureStudent(out var studentId) is { } err) return err;
        var result = await wrongQuestionService.GetDetailAsync(id, studentId, ct);
        if (result is null) return NotFound();
        return Ok(result);
    }

    [HttpPut("{id:long}/review")]
    [ProducesResponseType(typeof(UpdateWrongQuestionReviewResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<UpdateWrongQuestionReviewResponse>> UpdateReview(
        long id,
        [FromBody] UpdateWrongQuestionReviewRequest request,
        CancellationToken ct)
    {
        if (currentUser.EnsureStudent(out var studentId) is { } err) return err;
        try
        {
            var result = await wrongQuestionService.UpdateReviewAsync(id, studentId, request, ct);
            if (result is null) return NotFound();
            return Ok(result);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }
    }
}
