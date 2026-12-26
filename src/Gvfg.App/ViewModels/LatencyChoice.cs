namespace Gvfg.App.ViewModels;

public sealed record LatencyChoice(int Milliseconds, string Name, string Description)
{
    public override string ToString() => Name;
}
