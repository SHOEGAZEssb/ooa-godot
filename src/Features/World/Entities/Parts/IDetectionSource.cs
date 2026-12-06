namespace Oracles;

internal interface IDetectionSource
{
    Vector2 DetectionPosition { get; }
    int DetectionAngle { get; }
    void SignalDetection();
}
