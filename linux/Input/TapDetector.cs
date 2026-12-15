namespace AmbientTyper;

/// <summary>
/// Spots tap-to-click on one touchpad from its raw events, the way the desktop's input library (libinput) does: one or
/// more fingers touch and lift again quickly, without moving. The touchpad itself never reports a click for a tap
/// (the desktop makes one up), so this is the only way to hear it. One finger is a left click, two a right click and
/// three a middle click, like Ubuntu's default.
///
/// Fingers rarely land or lift at exactly the same moment, so a multi-finger tap comes in stages (one finger, two,
/// one again). Like libinput, each stage gets its own time limit, and movement is measured within a stage: the
/// touchpad's position follows the first finger down, so it jumps when that finger lifts first.
/// </summary>
sealed class TapDetector
{
    // Event types and codes (linux/input-event-codes.h).
    public const ushort EV_SYN = 0, EV_KEY = 1, EV_ABS = 3;
    public const ushort SYN_REPORT = 0;
    public const ushort ABS_X = 0, ABS_Y = 1;
    public const int BTN_LEFT = 0x110, BTN_RIGHT = 0x111, BTN_MIDDLE = 0x112;
    public const int BTN_TOOL_FINGER = 0x145, BTN_TOOL_QUINTTAP = 0x148, BTN_TOUCH = 0x14a;
    public const int BTN_TOOL_DOUBLETAP = 0x14d, BTN_TOOL_TRIPLETAP = 0x14e, BTN_TOOL_QUADTAP = 0x14f;

    /// <summary>libinput's tap timeout: a stage of a touch that lasts longer is a press or a move, not a tap.</summary>
    public const long MaxStageMicros = 180_000;
    /// <summary>A whole multi-finger tap, from the first finger down to the last one up.</summary>
    public const long MaxTapMicros = 500_000;
    /// <summary>How far a finger may wander during a tap.</summary>
    public const double MaxMoveMm = 2.0;

    const int None = int.MinValue;

    readonly int maxMoveX, maxMoveY;
    bool touching, cancelled;
    long touchStart, stageStart;
    int fingers;                       // the most fingers down at once during this touch
    int refX = None, refY = None;      // where the current stage started
    int frameX = None, frameY = None;  // position reported in the frame being read
    bool stageChangedInFrame;

    /// <param name="unitsPerMmX">The touchpad's resolution (units per mm) across, or 0 if it doesn't say.</param>
    /// <param name="rangeX">The width of the touchpad's coordinate range, used when the resolution is unknown.</param>
    public TapDetector(int unitsPerMmX, int unitsPerMmY, int rangeX, int rangeY)
    {
        maxMoveX = unitsPerMmX > 0 ? (int)(MaxMoveMm * unitsPerMmX) : Math.Max(1, rangeX / 50);
        maxMoveY = unitsPerMmY > 0 ? (int)(MaxMoveMm * unitsPerMmY) : Math.Max(1, rangeY / 50);
    }

    /// <summary>
    /// Feeds one event. Returns the button a finished tap clicks ("MouseLeft", "MouseRight" or "MouseMiddle"), or null.
    /// </summary>
    /// <param name="micros">The event's timestamp in microseconds.</param>
    /// <param name="ignoreNewTouch">True to ignore a touch that starts now (for example, just after typing).</param>
    public string? Feed(ushort type, ushort code, int value, long micros, bool ignoreNewTouch = false)
    {
        if (type == EV_KEY)
        {
            switch (code)
            {
                case BTN_TOUCH when value == 1:
                    touching = true;
                    cancelled = ignoreNewTouch;
                    touchStart = stageStart = micros;
                    fingers = 1;
                    refX = refY = frameX = frameY = None;
                    stageChangedInFrame = true;
                    break;

                case BTN_TOUCH when value == 0:
                    if (!touching) break;
                    touching = false;
                    if (cancelled || micros - stageStart > MaxStageMicros || micros - touchStart > MaxTapMicros) break;
                    return fingers switch
                    {
                        1 => "MouseLeft",
                        2 => "MouseRight",
                        3 => "MouseMiddle",
                        _ => null,
                    };

                case BTN_TOOL_FINGER: FingersChanged(1, value, micros); break;
                case BTN_TOOL_DOUBLETAP: FingersChanged(2, value, micros); break;
                case BTN_TOOL_TRIPLETAP: FingersChanged(3, value, micros); break;
                case BTN_TOOL_QUADTAP: FingersChanged(4, value, micros); break;
                case BTN_TOOL_QUINTTAP: FingersChanged(5, value, micros); break;

                // Pressing the touchpad down is a real click, which makes its own sound.
                case BTN_LEFT or BTN_RIGHT or BTN_MIDDLE:
                    cancelled = true;
                    break;
            }
        }
        else if (type == EV_ABS && touching)
        {
            if (code == ABS_X) frameX = value;
            else if (code == ABS_Y) frameY = value;
        }
        else if (type == EV_SYN && code == SYN_REPORT && touching)
        {
            // A frame is complete. A new stage measures from here; otherwise check how far the finger has gone.
            if (stageChangedInFrame)
            {
                if (frameX != None) refX = frameX;
                if (frameY != None) refY = frameY;
            }
            else
            {
                if (Moved(ref refX, frameX, maxMoveX) || Moved(ref refY, frameY, maxMoveY)) cancelled = true;
            }
            frameX = frameY = None;
            stageChangedInFrame = false;
        }
        return null;
    }

    /// <summary>A finger landed or lifted (the touchpad reports how many are down): a new stage starts.</summary>
    void FingersChanged(int count, int value, long micros)
    {
        if (!touching) return;
        if (micros - stageStart > MaxStageMicros) cancelled = true;
        stageStart = micros;
        stageChangedInFrame = true;
        if (value == 1) fingers = Math.Max(fingers, count);
    }

    static bool Moved(ref int reference, int now, int limit)
    {
        if (now == None) return false;
        if (reference == None) { reference = now; return false; }
        return Math.Abs(now - reference) > limit;
    }
}
