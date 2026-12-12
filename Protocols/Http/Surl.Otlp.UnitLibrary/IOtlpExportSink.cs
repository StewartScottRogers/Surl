namespace Surl.Otlp;

/// <summary>
/// Where <see cref="OtlpReceiver" /> hands each export it decoded (ADR-0212 decision 1). The <c>otlp</c> store implements it;
/// a rejected export never reaches it.
/// </summary>
public interface IOtlpExportSink
{
    /// <summary>Takes the spans of one accepted trace export.</summary>
    /// <param name="export">What is known of the export besides its records.</param>
    /// <param name="spans">The spans in the order sent; empty for an empty export.</param>
    void AcceptSpans(OtlpExport export, IReadOnlyList<OtlpSpan> spans);

    /// <summary>Takes the metrics of one accepted metrics export.</summary>
    /// <param name="export">What is known of the export besides its records.</param>
    /// <param name="metrics">The metrics in the order sent; empty for an empty export.</param>
    void AcceptMetrics(OtlpExport export, IReadOnlyList<OtlpMetric> metrics);

    /// <summary>Takes the log records of one accepted logs export.</summary>
    /// <param name="export">What is known of the export besides its records.</param>
    /// <param name="logs">The log records in the order sent; empty for an empty export.</param>
    void AcceptLogs(OtlpExport export, IReadOnlyList<OtlpLogRecord> logs);
}
