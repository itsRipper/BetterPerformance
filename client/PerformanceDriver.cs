using BetterPerformance.Game;
using UnityEngine;

namespace BetterPerformance;

public sealed class PerformanceDriver : MonoBehaviour
{
    internal Raid? Raid;

    public PerformanceDriver(IntPtr pointer) : base(pointer) { }

    private void Update()
    {
        Raid?.Update(Time.deltaTime);
    }

    private void OnDestroy() => Raid?.End();
}
