namespace BetterPerformance.Game;

internal interface IOptimisation
{
    string Name { get; }
    bool Enabled { get; }
    void Start();
    void Tick(float deltaTime);
    void Stop();
}
