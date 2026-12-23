namespace AcomaView.Core.Models;

public sealed record LevelsAdjustment(
    double BlackPoint,
    double WhitePoint,
    double Exposure,
    double Contrast,
    double Highlights,
    double Shadows);
