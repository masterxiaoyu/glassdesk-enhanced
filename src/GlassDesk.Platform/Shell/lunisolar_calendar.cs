using System.Globalization;

namespace GlassDesk.Platform.Shell;

/// <summary>农历日期信息。</summary>
public sealed record LunisolarDate(
  int SolarYear,
  int LunisolarYear,
  int Month,        // 农历月，1-12；闰月为正
  bool IsLeapMonth,
  int Day,          // 农历日，1-30
  string MonthName, // 如"冬月""闰六月"
  string DayName,   // 如"初一""十五"
  string YearName   // 干支+生肖，如"丙午年 马"
);

/// <summary>
/// 公历与农历的转换、农历月日名称、二十四节气与中国传统节日。
/// </summary>
/// <remarks>
/// 农历转换基于 <see cref="ChineseLunisolarCalendar"/>；节气使用 21 世纪近似公式，
/// 精度到天，足够日历展示使用。
/// </remarks>
public static class LunisolarCalendar
{
  private static readonly ChineseLunisolarCalendar Calendar = new();

  private static readonly string[] MonthNames =
  {
    "正月", "二月", "三月", "四月", "五月", "六月",
    "七月", "八月", "九月", "十月", "冬月", "腊月",
  };

  private static readonly string[] DayNames =
  {
    "初一", "初二", "初三", "初四", "初五", "初六", "初七", "初八",
    "初九", "初十", "十一", "十二", "十三", "十四", "十五", "十六",
    "十七", "十八", "十九", "二十", "廿一", "廿二", "廿三", "廿四",
    "廿五", "廿六", "廿七", "廿八", "廿九", "三十",
  };

  // 天干、地支、生肖
  private static readonly string[] HeavenlyStems =
    { "甲", "乙", "丙", "丁", "戊", "己", "庚", "辛", "壬", "癸" };
  private static readonly string[] EarthlyBranches =
    { "子", "丑", "寅", "卯", "辰", "巳", "午", "未", "申", "酉", "戌", "亥" };
  private static readonly string[] Zodiacs =
    { "鼠", "牛", "虎", "兔", "龙", "蛇", "马", "羊", "猴", "鸡", "狗", "猪" };

  // 二十四节气，顺序从小寒起。每个元素：(名称, 21世纪世纪常数 C)
  // 公式：D = floor(Y*0.2422 + C) - floor(Y/4)，Y=年份后两位
  private static readonly (string Name, double C)[] SolarTerms =
  {
    ("小寒", 6.11),    ("大寒", 20.84),
    ("立春", 4.6295),  ("雨水", 19.4599),
    ("惊蛰", 6.3826),  ("春分", 21.4155),
    ("清明", 5.59),    ("谷雨", 20.888),
    ("立夏", 6.318),   ("小满", 21.86),
    ("芒种", 6.5),     ("夏至", 22.2),
    ("小暑", 7.928),   ("大暑", 23.65),
    ("立秋", 8.35),    ("处暑", 23.95),
    ("白露", 8.44),    ("秋分", 23.822),
    ("寒露", 9.098),   ("霜降", 24.218),
    ("立冬", 8.218),   ("小雪", 23.08),
    ("大雪", 7.9),     ("冬至", 22.6),
  };

  /// <summary>将公历日期转换为农历信息。</summary>
  public static LunisolarDate FromDateTime(DateTime date)
  {
    var year = Calendar.GetYear(date);
    var month = Calendar.GetMonth(date);
    var day = Calendar.GetDayOfMonth(date);
    var leapMonth = Calendar.GetLeapMonth(year);
    var isLeap = leapMonth > 0 && month == leapMonth;
    // GetMonth 在闰月时返回闰月序数（如闰六月返回 7），需还原为实际月序
    var actualMonth = isLeap ? month - 1 : (leapMonth > 0 && month > leapMonth ? month - 1 : month);
    actualMonth = Math.Clamp(actualMonth, 1, 12);

    var monthName = (isLeap ? "闰" : "") + MonthNames[actualMonth - 1];
    var dayName = DayNames[Math.Clamp(day - 1, 0, DayNames.Length - 1)];

    var yearStem = (year - 4) % 10;
    var yearBranch = (year - 4) % 12;
    if (yearStem < 0) yearStem += 10;
    if (yearBranch < 0) yearBranch += 12;
    var yearName = $"{HeavenlyStems[yearStem]}{EarthlyBranches[yearBranch]}年 {Zodiacs[yearBranch]}";

    return new LunisolarDate(
      date.Year, year, actualMonth, isLeap, day,
      monthName, dayName, yearName);
  }

  /// <summary>当日若为二十四节气则返回节气名，否则返回 null。</summary>
  public static string? SolarTerm(DateTime date)
  {
    var y = date.Year % 100;
    var l = y / 4;
    for (var i = 0; i < SolarTerms.Length; i++)
    {
      var month = i / 2 + 1;
      if (month != date.Month) continue;
      var d = (int)Math.Floor(y * 0.2422 + SolarTerms[i].C) - l;
      if (d == date.Day) return SolarTerms[i].Name;
    }
    return null;
  }

  /// <summary>当日若为中国传统节日则返回节日名，否则返回 null。</summary>
  public static string? Festival(DateTime date)
  {
    var lunisolar = FromDateTime(date);
    // 除夕：腊月最后一天
    if (lunisolar.Month == 12 && !lunisolar.IsLeapMonth)
    {
      var daysInMonth = Calendar.GetDaysInMonth(lunisolar.LunisolarYear, 12);
      if (lunisolar.Day == daysInMonth) return "除夕";
    }
    return (lunisolar.Month, lunisolar.Day, lunisolar.IsLeapMonth) switch
    {
      (1, 1, false) => "春节",
      (1, 15, false) => "元宵",
      (5, 5, false) => "端午",
      (7, 7, false) => "七夕",
      (8, 15, false) => "中秋",
      (9, 9, false) => "重阳",
      _ => null,
    };
  }
}
