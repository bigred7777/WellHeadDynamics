using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using WellheadDynamics.WellStrap.Reports;
using WellheadDynamics.WellStrap.Today;

namespace WellheadDynamics.WellStrap.ScheduledMail;

/// <summary>A message ready to send, with what the record says of it.</summary>
/// <param name="Summary">"25 things across 212 wells", "9 lines".</param>
/// <param name="IsEmpty">It has nothing to tell: no thing in any card, or no line.</param>
public sealed record BuiltMail(string Subject, string Html, string Text, string Summary, bool IsEmpty);

/// <summary>
/// The two scheduled messages: the Today page and a report, each in HTML and in plain text. Names
/// are plain text in a message and one button opens the page. The HTML is tables and inline styles,
/// with no pictures, scripts or style sheets, since mail programs drop them.
/// </summary>
public static class MailMessages
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    private const string Muted = "color:#64748b";
    private const string Button = "display:inline-block;background:#1d4ed8;color:#ffffff;text-decoration:none;font-weight:600;padding:11px 20px;border-radius:6px";

    /// <summary>Only what HTML gives meaning to is encoded; the message is sent as UTF-8, so "·" stays itself.</summary>
    private static string H(string? value) =>
        (value ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;").Replace("'", "&#39;");

    private static string Plural(int n, string one) => n == 1 ? $"1 {one}" : $"{n.ToString("N0", Culture)} {one}s";

    /// <summary>What each card is called and what it says it counts: the Today page's own words.</summary>
    public static (string Title, string What) Describe(TodayCardDto card, TodayLimitsDto limits) => card.Key switch
    {
        "down-now" => ("Down now", "Wells that are down, longest first."),
        "no-gauge" => ("No gauge yesterday", $"Tanks and meters in use with no entry for {card.To?.ToString("MMM d", Culture)}."),
        "tests-overdue" => ("Well tests overdue", $"Producing wells not tested in {limits.DaysBetweenTests} days, or never."),
        "under-target" => ("Under target", $"Oil over the last seven days more than {limits.PercentUnderTarget}% below target."),
        "units-due" => ("Pumping units due", "Units due an inspection, most overdue first."),
        "failed-again" => ("Failed again", "Wells that failed in the last 30 days within 90 days of the time before."),
        _ => (card.Key, "")
    };

    public static BuiltMail Today(TodayDto today, string organization, string siteAddress, string myMailAddress)
    {
        var isEmpty = today.Things == 0;
        var summary = isEmpty ? "nothing to show" : $"{Plural(today.Things, "thing")} across {Plural(today.Wells, "well")}";
        var head = $"{today.Date.ToString("dddd, MMMM d, yyyy", Culture)} · worked out at {today.WorkedOutAtText}";
        var mark = $"over {today.Limits.DaysDown} days";

        var text = new List<string> { head, "" };
        var html = new StringBuilder($"<p style=\"margin:0 0 20px;{Muted};font-size:13px\">{H(head)}</p>");
        foreach (var card in today.Cards)
        {
            var (title, what) = Describe(card, today.Limits);
            text.Add($"{card.Count} {title}");
            text.Add(what);
            html.Append("<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" style=\"border-collapse:collapse;margin:0 0 22px\">");
            html.Append($"<tr><td colspan=\"2\" style=\"padding:0 0 2px;font-size:16px;font-weight:600\"><span style=\"font-size:22px;font-weight:700;{(card.Count == 0 ? "color:#94a3b8" : "")}\">{card.Count}</span> &nbsp;<span>{H(title)}</span></td></tr>");
            html.Append($"<tr><td colspan=\"2\" style=\"padding:0 0 6px;{Muted};font-size:13px\">{H(what)}</td></tr>");
            if (card.Count == 0)
            {
                text.Add("  Nothing to show.");
                html.Append("<tr><td colspan=\"2\" style=\"color:#065f46;font-size:13px\">Nothing to show.</td></tr>");
            }
            else
            {
                foreach (var line in card.Lines)
                {
                    var name = line.What == null ? line.Name : $"{line.Name} · {line.What}";
                    text.Add($"  {name}: {line.Detail}{(line.Marked ? $" ({mark})" : "")}");
                    var marked = line.Marked ? $"<span style=\"background:#fee2e2;color:#991b1b;font-size:12px;font-weight:600;padding:1px 8px;border-radius:10px\">{H(mark)}</span> &nbsp;" : "";
                    html.Append($"<tr><td style=\"padding:6px 8px 6px 0;border-top:1px solid #f1f5f9\">{H(name)}</td><td align=\"right\" style=\"padding:6px 0;border-top:1px solid #f1f5f9;white-space:nowrap\">{marked}{H(line.Detail)}</td></tr>");
                }

                if (card.More > 0)
                {
                    text.Add($"  and {card.More} more");
                    html.Append($"<tr><td colspan=\"2\" style=\"padding:6px 0 0;{Muted};font-size:13px\">and {card.More} more</td></tr>");
                }
            }

            text.Add("");
            html.Append("</table>");
        }

        text.Add($"Open Today in WellStrap: {siteAddress}");
        html.Append($"<p style=\"margin:4px 0 0\"><a href=\"{H(siteAddress)}\" style=\"{Button}\">Open Today in WellStrap</a></p>");
        return new BuiltMail($"Today at {organization}: {summary}", Page(html.ToString(), organization, myMailAddress), Foot(text, organization, myMailAddress), summary, isEmpty);
    }

    public static BuiltMail Report(ReportResultDto result, string organization, string reportAddress, string myMailAddress)
    {
        var columns = result.Info.Columns;
        var dates = result.Dates == ReportDates.None || result.From == null || result.To == null ? null : ReportDatesRule.Describe(result.Dates, result.From.Value, result.To.Value);
        if (dates != null && dates.StartsWith("As of ", StringComparison.Ordinal))
        {
            dates = "as of " + dates[6..];
        }

        var isEmpty = result.RowCount == 0;
        var summary = isEmpty ? "No lines" : Plural(result.RowCount, "line");
        var ran = $"{summary} · run {result.RanAtText}";
        var more = result.RowCount - result.ShownCount;
        var moreText = more > 0 ? $"and {Plural(more, "more line")}" : null;

        var text = new List<string> { result.Info.Title };
        var html = new StringBuilder($"<p style=\"margin:0;font-size:18px;font-weight:600\">{H(result.Info.Title)}</p>");
        if (!string.IsNullOrWhiteSpace(result.FiltersText))
        {
            text.Add(result.FiltersText);
            html.Append($"<p style=\"margin:2px 0 0;{Muted};font-size:13px\">{H(result.FiltersText)}</p>");
        }

        text.Add(ran);
        text.Add("");
        html.Append($"<p style=\"margin:2px 0 16px;{Muted};font-size:13px\">{H(ran)}</p>");

        if (isEmpty)
        {
            text.Add("No lines.");
            html.Append("<p style=\"margin:0 0 16px\">No lines.</p>");
        }
        else
        {
            const string cell = "padding:6px 8px;border-top:1px solid #f1f5f9";
            string Align(ReportColumnDto column) => column.Type is ColumnType.Integer or ColumnType.Number ? " align=\"right\"" : " align=\"left\"";
            string Row(string?[] cells, string style, string tag = "td") =>
                "<tr>" + string.Concat(cells.Select((value, i) => $"<{tag}{Align(columns[i])} style=\"{style}\">{H(value)}</{tag}>")) + "</tr>";
            string?[] Labelled(string label, object?[] sums)
            {
                var cells = columns.Select((column, i) => CellText(column, i < sums.Length ? sums[i] : null)).ToArray();
                // The label goes in the first column, which never adds up; if it does, the figure stays.
                cells[0] = string.IsNullOrEmpty(cells[0]) ? label : $"{label} {cells[0]}";
                return cells;
            }

            text.Add(string.Join(" | ", columns.Select(x => x.Label)));
            html.Append("<table width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" style=\"border-collapse:collapse;font-size:13px\">");
            html.Append(Row(columns.Select(x => (string?)x.Label).ToArray(), $"padding:6px 8px;border-bottom:2px solid #e2e8f0;{Muted};font-size:12px", "th"));
            foreach (var group in result.Groups)
            {
                if (group.Heading != null)
                {
                    var heading = result.Info.GroupLabel == null ? group.Heading : $"{result.Info.GroupLabel}: {group.Heading}";
                    text.Add(heading);
                    html.Append($"<tr><td colspan=\"{columns.Count}\" style=\"padding:10px 8px 4px;font-weight:600;background:#f8fafc\">{H(heading)}</td></tr>");
                }

                foreach (var row in group.Rows)
                {
                    var cells = columns.Select((column, i) => CellText(column, i < row.Cells.Length ? row.Cells[i] : null)).ToArray();
                    if (!string.IsNullOrWhiteSpace(row.Note))
                    {
                        cells[^1] = $"{cells[^1]} ({row.Note})";
                    }

                    text.Add(string.Join(" | ", cells));
                    html.Append(Row(cells, cell));
                }

                if (group.Heading != null && group.Subtotals != null)
                {
                    var cells = Labelled("Subtotal", group.Subtotals);
                    text.Add(string.Join(" | ", cells));
                    html.Append(Row(cells, $"{cell};font-weight:600"));
                }
            }

            if (moreText != null)
            {
                text.Add(moreText);
                html.Append($"<tr><td colspan=\"{columns.Count}\" style=\"{cell};{Muted}\">{H(moreText)}</td></tr>");
            }

            if (result.Totals != null)
            {
                var cells = Labelled("Total", result.Totals);
                text.Add(string.Join(" | ", cells));
                html.Append(Row(cells, "padding:6px 8px;border-top:2px solid #e2e8f0;font-weight:700"));
            }

            html.Append("</table>");
        }

        foreach (var note in result.Notes)
        {
            text.Add(note);
            html.Append($"<p style=\"margin:10px 0 0;{Muted};font-size:13px\">{H(note)}</p>");
        }

        text.Add("");
        text.Add($"Open the full report in WellStrap: {reportAddress}");
        html.Append($"<p style=\"margin:18px 0 0\"><a href=\"{H(reportAddress)}\" style=\"{Button}\">Open the full report in WellStrap</a></p>");
        var subject = $"{result.Info.Title}{(dates == null ? "" : $", {dates}")} · {organization}";
        return new BuiltMail(subject, Page(html.ToString(), organization, myMailAddress, wide: true), Foot(text, organization, myMailAddress), summary, isEmpty);
    }

    /// <summary>A cell as the screen shows it: dates and months in words, numbers with their thousands and the column's decimals.</summary>
    public static string CellText(ReportColumnDto column, object? value)
    {
        switch (value)
        {
            case null:
                return "";
            case bool yes:
                return yes ? "Yes" : "No";
            case DateOnly date:
                return date.ToString(column.Type == ColumnType.Month ? "MMM yyyy" : "MMM d, yyyy", Culture);
            case DateTime moment:
                return moment.ToString(column.Type == ColumnType.Month ? "MMM yyyy" : "MMM d, yyyy", Culture);
            case IFormattable number when column.Type == ColumnType.Integer:
                return Convert.ToDecimal(number, Culture).ToString("N0", Culture);
            case IFormattable number when column.Type == ColumnType.Number:
                return Convert.ToDecimal(number, Culture).ToString($"N{column.Decimals}", Culture);
            default:
                return Convert.ToString(value, Culture) ?? "";
        }
    }

    private static string Foot(List<string> text, string organization, string myMailAddress)
    {
        text.Add("");
        text.Add($"{organization} · sent by WellStrap because you scheduled it.");
        text.Add($"Change or stop it in My mail: {myMailAddress}");
        return string.Join("\n", text);
    }

    private static string Page(string body, string organization, string myMailAddress, bool wide = false) =>
        "<!doctype html><html><body style=\"margin:0;padding:24px;background:#f8fafc;font-family:Segoe UI,Helvetica,Arial,sans-serif;color:#0f172a;font-size:15px;line-height:1.5\">"
        + $"<div style=\"max-width:{(wide ? 760 : 600)}px;margin:0 auto;background:#ffffff;border:1px solid #e2e8f0;border-radius:8px\">"
        + $"<div style=\"padding:28px 32px\">{body}</div>"
        + $"<div style=\"border-top:1px solid #e2e8f0;padding:14px 32px;{Muted};font-size:12px\">{H(organization)} · sent by WellStrap because you scheduled it. "
        + $"<a href=\"{H(myMailAddress)}\" style=\"color:#1d4ed8\">Change or stop it in My mail</a>.</div>"
        + "</div></body></html>";
}
