using System.Diagnostics;

namespace Application.Observability;

/// <summary>
/// ActivitySources para distributed tracing (OpenTelemetry)
/// </summary>
internal static class ActivitySources
{
    /// <summary>
    /// ActivitySource para operações de importação de produtos
    /// </summary>
    public static readonly ActivitySource ProductImport = new("VtexCoding.ProductImport", "1.0.0");
}

