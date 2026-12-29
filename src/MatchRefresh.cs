using System.Threading;

// The UI observes game process IDs. Only the input thread can consume a
// request, after it has seen the controls idle for a continuous interval.
sealed class MatchRefresh
{
    const int LoadDelay = 10000, LatestStart = 20000, IdleTime = 250, RequestLifetime = 6000;
    int lastPid = -1;
    long scheduled = -1, deadline, seen, idleSince = -1;

    public bool Observe(int pid, long now)
    {
        if (pid != lastPid)
        {
            bool first = lastPid < 0;
            scheduled = -1;
            // A single failed process lookup must not re-arm the same match.
            if (pid != 0 || first)
            {
                lastPid = pid;
                if (!first && pid != 0)
                    scheduled = now;
            }
            return false;
        }
        if (scheduled < 0 || now - scheduled < LoadDelay)
            return false;
        bool inTime = now - scheduled <= LatestStart;
        scheduled = -1;
        return inTime;
    }

    public void CancelPending() => scheduled = -1;
    public bool Waiting => Volatile.Read(ref deadline) != 0;
    public bool Request(long now) => Interlocked.CompareExchange(ref deadline, now + RequestLifetime, 0) == 0;

    public bool Ready(long now, bool neutral)
    {
        long until = Volatile.Read(ref deadline);
        if (until == 0)
            return false;
        if (seen != until)
        {
            seen = until;
            idleSince = -1;
        }
        if (now >= until)
        {
            Interlocked.CompareExchange(ref deadline, 0, until);
            return false;
        }
        if (!neutral)
            idleSince = -1;
        else if (idleSince < 0)
            idleSince = now;
        return idleSince >= 0 && now - idleSince >= IdleTime &&
            Interlocked.CompareExchange(ref deadline, 0, until) == until;
    }

    public void Reset()
    {
        lastPid = -1;
        scheduled = -1;
        Interlocked.Exchange(ref deadline, 0);
    }
}
