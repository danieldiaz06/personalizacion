using System;

namespace MacWin.Dock
{
    /// <summary>
    /// Decides when the Dock hides and comes back. It only gets times and positions (no Win32 or WPF),
    /// so it can be tested on its own. Distances are DIPs, times are milliseconds.
    /// </summary>
    public class HideLogic
    {
        // a window has to stay over the Dock, or away from it, for a moment: switching windows doesn't make it blink
        public const double CoverDelay = 100, UncoverDelay = 250;
        // resting on the bottom edge: under the Dock, elsewhere on the edge, and with the button down (selecting, dragging)
        public const double RevealDelay = 80, RevealFarDelay = 250, RevealPressedDelay = 500;
        // after leaving: quick if the mouse is well away, with patience if it is still close
        public const double LeaveNearDelay = 450, LeaveFarDelay = 180;
        // margin around the Dock that still counts as being on it, and from where the mouse is "well away"
        const double Margin = 24, FarMargin = 120;

        public struct Input
        {
            public bool Always;         // hide even if no window is in the way
            public bool Covering;       // a window is over the Dock's place
            public bool Hold;           // a menu, a drag, the previews...: don't hide now
            public bool Pressed;        // left button down
            public bool OnScreen;       // the mouse is on the Dock's monitor
            public double FromBottom;   // mouse to the bottom edge
            public double FromCentre;   // mouse to the Dock's centre, sideways
            public double HalfWidth, Height;   // the Dock, with its gap below
        }

        bool covered;
        double coverChange, edge, away;

        public void Reset() { edge = away = 0; }

        /// <summary>Should the Dock be shown after these ms?</summary>
        public bool Step(bool shown, double ms, Input i)
        {
            if (i.Covering == covered) coverChange = 0;
            else if ((coverChange += ms) >= (i.Covering ? CoverDelay : UncoverDelay)) { covered = i.Covering; coverChange = 0; }
            if (!i.Always && !covered) { Reset(); return true; }

            bool onEdge = i.OnScreen && i.FromBottom <= 2;
            bool above = i.OnScreen && i.FromCentre <= i.HalfWidth + Margin;
            if (!shown)
            {
                away = 0;
                edge = onEdge ? edge + ms : 0;
                if (edge < (i.Pressed ? RevealPressedDelay : above ? RevealDelay : RevealFarDelay)) return false;
                edge = 0;
                return true;
            }
            edge = 0;
            // the whole bottom edge counts: the Dock may have been called from a corner
            if (i.Hold || onEdge || (above && i.FromBottom <= i.Height + Margin)) { away = 0; return true; }
            bool far = !i.OnScreen || i.FromBottom > i.Height + FarMargin;
            away += ms;
            if (away < (far ? LeaveFarDelay : LeaveNearDelay)) return true;
            away = 0;
            return false;
        }
    }
}
