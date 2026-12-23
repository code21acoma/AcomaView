namespace AcomaView.Core.Models;

public sealed record ColorAdjustment(
    double Brightness,
    double Contrast,
    double RedBalance,
    double GreenBalance,
    double BlueBalance,
    double Gamma);
