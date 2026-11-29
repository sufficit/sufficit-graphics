namespace Sufficit.Graphics.WebGpu.Native;

/// <summary>
/// Difference between two images with the metric of <c>tests/visual/run.mjs</c>: the mean absolute difference per
/// channel (0 to 255) and the share of pixels whose largest channel difference exceeds a threshold.
/// </summary>
/// <param name="MeanDifference">Mean absolute RGB difference per channel, 0 to 255.</param>
/// <param name="OffShare">Share of pixels off by more than the threshold, 0 to 1.</param>
/// <param name="Threshold">Per-pixel threshold in levels.</param>
public readonly record struct ImageComparison(double MeanDifference, double OffShare, int Threshold);
