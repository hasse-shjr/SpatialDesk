// Per-receiver monotonic gate. A budget of zero keeps the original source cadence.
internal struct PanelDecodePolicy
{
    internal static int Budget(bool enabled, bool shown, bool selected, bool inView, bool distant)
    {
        if (!enabled) return 0;
        if (!shown) return -1;
        if (selected) return 0;
        if (!inView) return 2;
        return distant ? 10 : 0;
    }

    int previous;
    long last;
    bool hasFrame;

    internal bool Accept(int budget, long now, long ticksPerSecond)
    {
        bool changed = previous != budget;
        previous = budget;
        if (budget < 0) return false;
        if (budget > 0 && hasFrame && !changed && now >= last &&
            now - last < ticksPerSecond / budget) return false;
        last = now;
        hasFrame = true;
        return true;
    }
}
