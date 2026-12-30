using HomeworkTutor.Application.Auth;
using Microsoft.AspNetCore.Mvc;

namespace HomeworkTutor.Api.Auth;

public static class CurrentUserExtensions
{
    public static ActionResult? EnsureStudent(this ICurrentUser user, out long studentId)
    {
        studentId = 0;
        if (!user.IsAuthenticated || user.UserId <= 0)
            return new UnauthorizedResult();
        if (user.StudentId <= 0)
            return new BadRequestObjectResult("尚未绑定学生档案，请先完善孩子信息");
        studentId = user.StudentId;
        return null;
    }
}
