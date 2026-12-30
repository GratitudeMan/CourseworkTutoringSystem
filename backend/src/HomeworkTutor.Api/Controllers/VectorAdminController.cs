using HomeworkTutor.Application.Vector;
using Microsoft.AspNetCore.Mvc;

namespace HomeworkTutor.Api.Controllers;

[ApiController]
[Route("api/v1/admin/vector")]
public class VectorAdminController(
    IPublicQuestionIndexService indexService,
    IRagRetrievalService ragService) : ControllerBase
{
    [HttpPost("index")]
    public async Task<ActionResult<VectorIndexResult>> TriggerIndex(CancellationToken ct)
    {
        var result = await indexService.RunDailySyncAsync(ct);
        return Ok(result);
    }

    [HttpGet("search")]
    public async Task<ActionResult<IReadOnlyList<RagHit>>> Search(
        [FromQuery] string q,
        [FromQuery] VectorDocType? docType = null,
        [FromQuery] byte? grade = null,
        [FromQuery] int topK = 5,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(q)) return BadRequest("q 不能为空");

        var hits = await ragService.SearchAsync(new RagQuery(q, docType, grade, TopK: topK), ct);
        return Ok(hits);
    }
}
