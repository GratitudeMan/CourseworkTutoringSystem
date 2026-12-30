namespace HomeworkTutor.Application.Students;



public record StudentProfileDto(

    long Id,

    string NickName,

    byte Grade,

    byte CurrentGradeFocus,

    byte Semester = 1);



public interface IStudentService

{

    Task<StudentProfileDto?> GetMeAsync(long studentId, CancellationToken ct);



    Task<StudentProfileDto?> UpdateMeAsync(

        long studentId,

        string nickName,

        byte grade,

        byte semester,

        CancellationToken ct);



    /// <summary>无学生时为 userId 创建档案；有则更新。</summary>

    Task<StudentProfileDto> UpsertForUserAsync(

        long userId,

        long studentId,

        string nickName,

        byte grade,

        byte semester,

        CancellationToken ct);

}


