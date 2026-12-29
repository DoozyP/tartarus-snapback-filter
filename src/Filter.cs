using System.Numerics;
sealed class SnapFilter
{
    Vector2 lastPush, candidate;
    double lastPushAt = -1000, guardUntil = -1000, candidateAt, quietAt = -1;
    // Time in monotonic milliseconds. Inputs are the original XInput axes / 32768.
    // Only arm on a fast collapse or a leap across the origin. A rolling turn
    // around the outside of the gate never enters the guard.
    public Vector2 Tick(double now, Vector2 v)
    {
        float r2 = v.LengthSquared();
        if (now >= guardUntil && now - lastPushAt <= 14 &&
            (r2 < .22f * .22f || Vector2.Dot(lastPush, v) < 0))
        {
            lastPushAt = -1000;
            guardUntil = now + 75;
            quietAt = -1;
            candidate = Vector2.Zero;
        }
        if (now < guardUntil)
        {
            if (r2 < .14f * .14f)
            {
                if (r2 > .04f * .04f)
                    quietAt = -1;
                else if (quietAt < 0)
                    quietAt = now;
                else if (now - quietAt >= 12)
                    guardUntil = now;
                candidate = Vector2.Zero;
                return Vector2.Zero;
            }
            quietAt = -1;
            if (candidate == Vector2.Zero || Vector2.Dot(candidate, v) < 0)
            {
                candidate = v;
                candidateAt = now;
            }
            // The measured first rebound lasts ~14 ms, subsequent lobes are
            // shorter. A held reversal or a fresh push can break the guard early.
            if (now - candidateAt < 17)
                return Vector2.Zero;
            guardUntil = now;
        }
        if (r2 >= .54f * .54f)
        {
            lastPush = v;
            lastPushAt = now;
        }
        return v;
    }
}
