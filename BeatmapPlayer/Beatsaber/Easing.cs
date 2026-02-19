using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace BeatmapPlayer.Beatsaber
{
    static class Easing
    {
        public static float EaseLinear(float x)
        {
            return clampZeroOne(x);
        }

        private static float clampZeroOne(float x) { 
            return Math.Min(Math.Max(x, 0), 1);
        }
    }
}
