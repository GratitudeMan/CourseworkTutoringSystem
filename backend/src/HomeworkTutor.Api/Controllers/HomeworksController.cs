using HomeworkTutor.Api.Auth;
using HomeworkTutor.Application.Auth;
using HomeworkTutor.Application.Common;
using HomeworkTutor.Application.Homework;
using Microsoft.AspNetCore.Mvc;

namespace HomeworkTutor.Api.Controllers;

[ApiController]
[Route("api/v1/homeworks")]
public class HomeworksController(
    IHomeworkService homeworkService,
    IHomeworkUploadService uploadService,
    IAnalysisQuotaService analysisQuota,
    ICurrentUser currentUser) : ControllerBase
{
    [HttpGet("analysis-quota")]
    [ProducesResponseType(typeof(AnalysisQuotaDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<AnalysisQuotaDto>> GetAnalysisQuota(CancellationToken ct)
    {
        if (currentUser.EnsureStudent(out var studentId) is { } err) return err;
        return Ok(await analysisQuota.GetAsync(studentId, ct));
    }

    [HttpPost("upload")]
    [RequestSizeLimit(15 * 1024 * 1024)]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(UploadHomeworkImageResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<UploadHomeworkImageResponse>> Upload(
        IFormFile file,
        CancellationToken ct)
    {
        if (currentUser.EnsureStudent(out var studentId) is { } err) return err;
        if (file.Length == 0)
            return BadRequest("请选择要上传的文件");

        await using var stream = file.OpenReadStream();
        try
        {
            var result = await uploadService.UploadAsync(
                stream,
                file.FileName,
                file.ContentType,
                studentId,
                $"{Request.Scheme}://{Request.Host}",
                ct);
            return Ok(result);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpGet]
    [ProducesResponseType(typeof(HomeworkListResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<HomeworkListResponse>> List(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? subject = null,
        CancellationToken ct = default)
    {
        if (currentUser.EnsureStudent(out var studentId) is { } err) return err;
        var result = await homeworkService.ListAsync(studentId, page, pageSize, subject, ct);
        return Ok(result);
    }

    [HttpPost]
    public async Task<ActionResult<CreateHomeworkResponse>> Create(
        [FromBody] CreateHomeworkRequest request,
        CancellationToken ct)
    {
        if (currentUser.EnsureStudent(out var studentId) is { } err) return err;
        try
        {
            var result = await homeworkService.CreateAsync(studentId, request, ct);
            return Ok(result);
        }
        catch (SystemBusyException ex)
        {
            if (ex.RetryAfterSeconds is int sec)
                Response.Headers.RetryAfter = sec.ToString();
            return StatusCode(StatusCodes.Status429TooManyRequests, new
            {
                code = SystemBusyException.ErrorCode,
                detail = ex.Message,
                title = "服务繁忙",
                retryAfterSeconds = ex.RetryAfterSeconds
            });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { detail = ex.Message, title = "无法创建作业" });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { detail = ex.Message, title = "参数错误" });
        }
    }

    [HttpGet("tasks/{taskId:long}")]
    public async Task<ActionResult<AnalysisTaskStatusResponse>> GetTaskStatus(long taskId, CancellationToken ct)
    {
        if (currentUser.EnsureStudent(out _) is { } err) return err;
        var result = await homeworkService.GetTaskStatusAsync(taskId, ct);
        if (result is null) return NotFound();
        return Ok(result);
    }

    [HttpGet("{id:long}/latest-task")]
    public async Task<ActionResult<AnalysisTaskStatusResponse>> GetLatestTask(long id, CancellationToken ct)
    {
        if (currentUser.EnsureStudent(out var studentId) is { } err) return err;
        var result = await homeworkService.GetLatestTaskByHomeworkAsync(id, studentId, ct);
        if (result is null) return NotFound();
        return Ok(result);
    }

    [HttpGet("{id:long}")]
    public async Task<ActionResult<HomeworkDetailResponse>> GetDetail(long id, CancellationToken ct)
    {
        if (currentUser.EnsureStudent(out var studentId) is { } err) return err;
        var result = await homeworkService.GetDetailAsync(id, studentId, ct);
        if (result is null) return NotFound();
        return Ok(result);
    }

    [HttpPost("{id:long}/retry")]
    [ProducesResponseType(typeof(CreateHomeworkResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<CreateHomeworkResponse>> Retry(long id, CancellationToken ct)
    {
        if (currentUser.EnsureStudent(out var studentId) is { } err) return err;
        try
        {
            var result = await homeworkService.RetryAsync(id, studentId, ct);
            return Ok(result);
        }
        catch (SystemBusyException ex)
        {
            if (ex.RetryAfterSeconds is int sec)
                Response.Headers.RetryAfter = sec.ToString();
            return StatusCode(StatusCodes.Status429TooManyRequests, new
            {
                code = SystemBusyException.ErrorCode,
                detail = ex.Message,
                title = "服务繁忙",
                retryAfterSeconds = ex.RetryAfterSeconds
            });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { detail = ex.Message, title = "无法重新分析" });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { detail = ex.Message, title = "参数错误" });
        }
    }

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id, CancellationToken ct)
    {
        if (currentUser.EnsureStudent(out var studentId) is { } err) return err;
        var ok = await homeworkService.DeleteAsync(id, studentId, ct);
        if (!ok) return NotFound();
        return NoContent();
    }
}
