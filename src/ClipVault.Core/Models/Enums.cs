using System.Text.Json.Serialization;

namespace ClipVault.Core.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ClipboardContentType
{
    PlainText = 0,
    Url = 1,
    Image = 2,
    Files = 3,
    Html = 4,
    CodeSnippet = 5
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AppThemeMode
{
    System = 0,
    Light = 1,
    Dark = 2
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ExpirationMode
{
    Never = 0,
    Days1 = 1,
    Days7 = 7,
    Days30 = 30,
    Days90 = 90,
    Days180 = 180,
    Custom = -1
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DateFilterMode
{
    AnyTime = 0,
    Today = 1,
    Last7Days = 2,
    Last30Days = 3
}
