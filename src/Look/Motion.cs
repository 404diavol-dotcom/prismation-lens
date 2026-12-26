using System;

static class Motion
{
    // Starts fast and stops gently. Takes and returns a number from 0 to 1.
    public static double SlowDown(double progress)
    {
        return 1 - Math.Pow(1 - progress, 3);
    }
}
