using HomeworkTutor.Application.Students;

using HomeworkTutor.Domain.Entities;

using SqlSugar;
using HomeworkTutor.Domain;



namespace HomeworkTutor.Infrastructure.Services;



public class StudentService(ISqlSugarClient db) : IStudentService

{

    public async Task<StudentProfileDto?> GetMeAsync(long studentId, CancellationToken ct)

    {

        if (studentId <= 0) return null;



        var students = await db.Queryable<Student>()

            .Where(x => x.Id == studentId)

            .Take(1)

            .ToListAsync(ct);



        if (students.Count == 0) return null;

        return ToDto(students[0]);

    }



    public async Task<StudentProfileDto?> UpdateMeAsync(

        long studentId,

        string nickName,

        byte grade,

        byte semester,

        CancellationToken ct)

    {

        if (studentId <= 0) return null;

        if (string.IsNullOrWhiteSpace(nickName))

            throw new ArgumentException("nickName 不能为空");

        if (grade is < 3 or > 9)

            throw new ArgumentException("grade 需在 3-9（小学三年级～初三）之间");

        semester = StudentSemester.Normalize(semester);



        var students = await db.Queryable<Student>()

            .Where(x => x.Id == studentId)

            .Take(1)

            .ToListAsync(ct);

        if (students.Count == 0) return null;



        var s = students[0];

        s.NickName = nickName.Trim();

        s.Grade = grade;

        s.CurrentGradeFocus = grade;

        s.Semester = semester;

        s.UpdatedAt = AppClock.ChinaNow;



        await db.Updateable(s)

            .UpdateColumns(x => new { x.NickName, x.Grade, x.CurrentGradeFocus, x.Semester, x.UpdatedAt })

            .ExecuteCommandAsync(ct);



        return ToDto(s);

    }



    public async Task<StudentProfileDto> UpsertForUserAsync(

        long userId,

        long studentId,

        string nickName,

        byte grade,

        byte semester,

        CancellationToken ct)

    {

        if (userId <= 0)

            throw new ArgumentException("userId 无效");

        if (string.IsNullOrWhiteSpace(nickName))

            throw new ArgumentException("nickName 不能为空");

        if (grade is < 3 or > 9)

            throw new ArgumentException("grade 需在 3-9（小学三年级～初三）之间");

        semester = StudentSemester.Normalize(semester);



        if (studentId > 0)

        {

            var updated = await UpdateMeAsync(studentId, nickName, grade, semester, ct);

            if (updated is not null) return updated;

        }



        var existing = await db.Queryable<Student>()

            .Where(s => s.UserId == userId)

            .OrderBy(s => s.Id)

            .Take(1)

            .ToListAsync(ct);

        if (existing.Count > 0)

        {

            var updated = await UpdateMeAsync(existing[0].Id, nickName, grade, semester, ct);

            return updated!;

        }



        var now = AppClock.ChinaNow;

        var created = new Student

        {

            UserId = userId,

            NickName = nickName.Trim(),

            Grade = grade,

            CurrentGradeFocus = grade,

            Semester = semester,

            DailyAnalysisLimit = 3,

            CreatedAt = now,

            UpdatedAt = now,

        };

        created.Id = await db.Insertable(created).ExecuteReturnIdentityAsync(ct);

        return ToDto(created);

    }



    private static StudentProfileDto ToDto(Student s) =>

        new(s.Id, s.NickName, s.Grade, s.CurrentGradeFocus, StudentSemester.Normalize(s.Semester));

}

