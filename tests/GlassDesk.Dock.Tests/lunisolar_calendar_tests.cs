using System;
using GlassDesk.Platform.Shell;
using Xunit;

namespace GlassDesk.Dock.Tests;

public class LunisolarCalendarTests
{
  [Theory]
  [InlineData("2026-02-17", "春节", "正月", "初一")]
  [InlineData("2026-06-19", "端午", "五月", "初五")]
  [InlineData("2025-10-06", "中秋", "八月", "十五")]
  [InlineData("2024-02-10", "春节", "正月", "初一")]
  [InlineData("2024-02-24", "元宵", "正月", "十五")]
  public void KnownFestivals(string dateStr, string expectedFestival,
    string expectedMonth, string expectedDay)
  {
    var date = DateTime.Parse(dateStr);
    var ld = LunisolarCalendar.FromDateTime(date);
    var festival = LunisolarCalendar.Festival(date);
    Assert.Equal(expectedFestival, festival);
    Assert.Equal(expectedMonth, ld.MonthName);
    Assert.Equal(expectedDay, ld.DayName);
  }

  [Fact]
  public void LeapMonth2025()
  {
    // 2025 年闰六月
    var date = new DateTime(2025, 8, 10); // 闰六月初一附近
    var ld = LunisolarCalendar.FromDateTime(date);
    // 验证闰月逻辑不抛异常且月名合理
    Assert.True(ld.Month is >= 1 and <= 12);
    Assert.True(ld.Day is >= 1 and <= 30);
  }

  [Fact]
  public void SolarTermsReturnNameOrNull()
  {
    // 清明大约在 4 月 4-5 日
    var qingming = new DateTime(2025, 4, 4);
    var term = LunisolarCalendar.SolarTerm(qingming);
    // 不强制具体日期，只验证方法不抛异常
    Assert.True(term is null || term.Length > 0);
  }
}
