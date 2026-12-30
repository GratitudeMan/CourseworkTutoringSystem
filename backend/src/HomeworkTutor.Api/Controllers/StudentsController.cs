using HomeworkTutor.Api.Auth;

using HomeworkTutor.Application.Auth;

using HomeworkTutor.Application.Students;

using Microsoft.AspNetCore.Mvc;



namespace HomeworkTutor.Api.Controllers;



[ApiController]

[Route("api/v1/students")]

public class StudentsController(IStudentService studentService, ICurrentUser currentUser) : ControllerBase

{

    public record UpdateStudentRequest(string NickName, byte Grade, byte? Semester = null);



    [HttpGet("me")]

    [ProducesResponseType(typeof(StudentProfileDto), StatusCodes.Status200OK)]

    public async Task<ActionResult<StudentProfileDto>> GetMe(CancellationToken ct)

    {

        if (!currentUser.IsAuthenticated || currentUser.UserId <= 0)

            return Unauthorized();



        // 微信新用户往往尚无 Student：返回空档案（非 404），前端据此进引导页

        if (currentUser.StudentId <= 0)

            return Ok(new StudentProfileDto(0, "", 0, 0, 0));



        var result = await studentService.GetMeAsync(currentUser.StudentId, ct);

        return Ok(result ?? new StudentProfileDto(0, "", 0, 0, 0));

    }



    [HttpPut("me")]

    [ProducesResponseType(typeof(StudentProfileDto), StatusCodes.Status200OK)]

    [ProducesResponseType(StatusCodes.Status400BadRequest)]

    [ProducesResponseType(StatusCodes.Status404NotFound)]

    public async Task<ActionResult<StudentProfileDto>> UpdateMe(

        [FromBody] UpdateStudentRequest request,

        CancellationToken ct)

    {

        if (!currentUser.IsAuthenticated || currentUser.UserId <= 0)

            return Unauthorized();



        try

        {

            var semester = request.Semester is > 0

                ? request.Semester.Value

                : StudentSemester.Detect(DateTime.Now);



            var result = await studentService.UpsertForUserAsync(

                currentUser.UserId,

                currentUser.StudentId,

                request.NickName,

                request.Grade,

                semester,

                ct);

            return Ok(result);

        }

        catch (ArgumentException ex)

        {

            return BadRequest(ex.Message);

        }

    }

}

