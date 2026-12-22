using System;

namespace Hector.Excel.Tests.Fixtures;

#nullable disable

public enum Colour
{
    Red,
    Green
}

public class ColouredRow
{
    public int Count { get; set; }
    public Colour Colour { get; set; }
}

public class DateAndTimeRow
{
    public DateOnly Day { get; set; }
    public TimeOnly Time { get; set; }
    public DateOnly? OptionalDay { get; set; }
    public TimeOnly? OptionalTime { get; set; }
}

public class LinkRow
{
    public string Link { get; set; }
}

public class Person
{
    public string Name { get; set; }
    public DateTime BirthDate { get; set; }
    public decimal Score { get; set; }
}

public class ReportRow
{
    public string Member { get; set; }
    public DateTime Date { get; set; }
    public decimal Hours { get; set; }
    public string Note { get; set; }
}

public class SequenceRow
{
    public string Label { get; set; }
}

public class WidthRow
{
    public string ShortColumn { get; set; }
    public string LongColumn { get; set; }
}
