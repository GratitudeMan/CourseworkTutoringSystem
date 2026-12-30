namespace HomeworkTutor.Application.Students;



/// <summary>学期：1=上学期，2=下学期。</summary>

public static class StudentSemester

{

    public const byte First = 1;

    public const byte Second = 2;



    public static byte Normalize(byte semester)

    {

        if (semester is First or Second) return semester;

        return Detect(DateTime.Now);

    }



    /// <summary>

    /// 中国大陆常见学制：2–7 月为下学期，其余（含暑假 8 月与 9–1 月）为上学期。

    /// </summary>

    public static byte Detect(DateTime localNow)

    {

        var m = localNow.Month;

        return m is >= 2 and <= 7 ? Second : First;

    }



    public static string Label(byte semester) =>

        semester == Second ? "下学期" : "上学期";

}


