using HomeworkTutor.Api.Auth;
using HomeworkTutor.Application.Auth;
using HomeworkTutor.Application.Training;
using Microsoft.AspNetCore.Mvc;

namespace HomeworkTutor.Api.Controllers;

[ApiController]
[Route("api/v1/training-plans")]
public class TrainingPlansController(
    ITrainingPlanService trainingPlanService,
    ITrainingVariantPrepService variantPrepService,
    ICurrentUser currentUser)
    : ControllerBase
{
    /// <summary>查询训练变式预生成进度；首次访问会为已分析作业自动入队。</summary>
    [HttpGet("variant-prep/{homeworkId:long}")]
    [ProducesResponseType(typeof(VariantPrepStatusDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<VariantPrepStatusDto>> GetVariantPrepStatus(
        long homeworkId,
        CancellationToken ct)
    {
        if (currentUser.EnsureStudent(out var studentId) is { } err) return err;
        try
        {
            var result = await variantPrepService.GetStatusAsync(homeworkId, studentId, ct);
            return Ok(result);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    /// <summary>手动触发变式预生成入队（可选）。</summary>
    [HttpPost("variant-prep/{homeworkId:long}")]
    [ProducesResponseType(typeof(VariantPrepStatusDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<VariantPrepStatusDto>> EnqueueVariantPrep(
        long homeworkId,
        CancellationToken ct)
    {
        if (currentUser.EnsureStudent(out var studentId) is { } err) return err;
        try
        {
            await variantPrepService.EnsureQueuedOrRunAsync(homeworkId, studentId, ct);
            var result = await variantPrepService.GetStatusAsync(homeworkId, studentId, ct);
            return Ok(result);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpPost("generate")]
    [ProducesResponseType(typeof(TrainingPlanDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<TrainingPlanDto>> Generate(
        [FromBody] GenerateTrainingPlanRequest request,
        CancellationToken ct)
    {
        if (currentUser.EnsureStudent(out var studentId) is { } err) return err;
        try
        {
            var result = await trainingPlanService.GenerateAsync(studentId, request, ct);
            return Ok(result);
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

    [HttpGet]
    [ProducesResponseType(typeof(TrainingPlanListResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<TrainingPlanListResponse>> List(
        [FromQuery] string statusGroup = "unfinished",
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        if (currentUser.EnsureStudent(out var studentId) is { } err) return err;
        var result = await trainingPlanService.ListAsync(studentId, statusGroup, page, pageSize, ct);
        return Ok(result);
    }

    [HttpGet("current")]
    [ProducesResponseType(typeof(TrainingPlanDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult<TrainingPlanDto>> GetCurrent(CancellationToken ct)
    {
        if (currentUser.EnsureStudent(out var studentId) is { } err) return err;
        var result = await trainingPlanService.GetCurrentAsync(studentId, ct);
        if (result is null) return NoContent();
        return Ok(result);
    }

    [HttpGet("{id:long}")]
    [ProducesResponseType(typeof(TrainingPlanDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TrainingPlanDto>> GetById(long id, CancellationToken ct)
    {
        if (currentUser.EnsureStudent(out var studentId) is { } err) return err;
        var result = await trainingPlanService.GetByIdAsync(studentId, id, ct);
        if (result is null) return NotFound();
        return Ok(result);
    }

    [HttpPost("{id:long}/abandon")]
    [ProducesResponseType(typeof(TrainingPlanDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TrainingPlanDto>> Abandon(long id, CancellationToken ct)
    {
        if (currentUser.EnsureStudent(out var studentId) is { } err) return err;
        try
        {
            var result = await trainingPlanService.AbandonAsync(studentId, id, ct);
            if (result is null) return NotFound();
            return Ok(result);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpPost("{id:long}/submit")]
    [ProducesResponseType(typeof(SubmitTrainingAnswerResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SubmitTrainingAnswerResponse>> Submit(
        long id,
        [FromBody] SubmitTrainingAnswerRequest request,
        CancellationToken ct)
    {
        if (currentUser.EnsureStudent(out var studentId) is { } err) return err;
        try
        {
            var result = await trainingPlanService.SubmitAsync(studentId, id, request, ct);
            if (result is null) return NotFound();
            return Ok(result);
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

    /// <summary>整卷提交：选择题/填空文本判分；应用题过程图 AI 判分。</summary>
    [HttpPost("{id:long}/batch-submit")]
    [ProducesResponseType(typeof(TrainingPlanDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TrainingPlanDto>> BatchSubmit(
        long id,
        [FromBody] BatchSubmitTrainingRequest request,
        CancellationToken ct)
    {
        if (currentUser.EnsureStudent(out var studentId) is { } err) return err;
        try
        {
            var result = await trainingPlanService.BatchSubmitAsync(studentId, id, request, ct);
            if (result is null) return NotFound();
            return Ok(result);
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

    [HttpPost("{id:long}/complete")]
    [ProducesResponseType(typeof(TrainingPlanDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TrainingPlanDto>> Complete(long id, CancellationToken ct)
    {
        if (currentUser.EnsureStudent(out var studentId) is { } err) return err;
        try
        {
            var result = await trainingPlanService.CompleteAsync(studentId, id, ct);
            if (result is null) return NotFound();
            return Ok(result);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }
}
