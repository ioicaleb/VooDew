using StardewModdingAPI;
using StardewValley;

namespace Flipbook;

/// <summary>The part of Free Yoga for Farmers' API used here.</summary>
public interface IFarmerYogaApi
{
    bool IsPosing(Farmer farmer);
}

/// <summary>
/// What each frame of the game's farmer sheet shows. The game draws the farmer's hair, hat, and arms separately, so
/// they only match the body when the direction and the set of arms fit the frame.
/// </summary>
public static class FarmerFrames
{
    private const int NoArms = -1, NormalArms = 6, SecondaryArms = 12;

    private static IFarmerYogaApi? farmerYoga;

    /// <summary>Connects to Free Yoga for Farmers if it's installed. Call once the game has launched.</summary>
    public static void Connect(IModRegistry registry) => farmerYoga = registry.GetApi<IFarmerYogaApi>("ioicaleb.farmeryoga");

    /// <summary>Whether a farmer has the game's own sheet. Other sheets (like Free Yoga for Farmers') number frames their own way.</summary>
    public static bool UsesGameSheet(Farmer who) =>
        // Its HD poses are drawn over the game's sheet, so the sheet's name alone doesn't show them.
        farmerYoga?.IsPosing(who) != true
        && who.FarmerRenderer.textureName.Value is { } name
        && (name.Contains("farmer_base", StringComparison.OrdinalIgnoreCase) || name.Contains("farmer_girl_base", StringComparison.OrdinalIgnoreCase));

    /// <summary>Which way the farmer faces in a frame: up, right, or down (a flipped right frame faces left).</summary>
    public static int Facing(int frame, bool flip = false)
    {
        switch (frame)
        {
            case (>= 6 and <= 9) or 11 or 17 or 20 or 21 or (>= 30 and <= 35) or 43 or 45 or (>= 48 and <= 52)
                or (>= 58 and <= 61) or 72 or 73 or 80 or 81 or 89 or 97 or 101 or 106 or 111 or 112 or (>= 114 and <= 117):
                return flip ? Game1.left : Game1.right;
            case (>= 12 and <= 15) or 22 or 23 or (>= 36 and <= 41) or 44 or 46 or 53 or (>= 62 and <= 65)
                or 71 or 76 or 77 or 82 or 83 or 113 or (>= 120 and <= 122):
                return Game1.up;
            default:
                return Game1.down;
        }
    }

    /// <summary>Whether a frame is drawn in swimwear, with its arms already part of the body.</summary>
    public static bool IsSwimsuit(int frame) => frame is (>= 108 and <= 110) or (>= 114 and <= 116) or (>= 120 and <= 122);

    /// <summary>The arms that fit a frame. The usual arms of 45 to 47 hold the slingshot's loose parts, and those of some
    /// swimwear frames hold panning tools.</summary>
    private static int Arms(int frame) => IsSwimsuit(frame) ? NoArms : frame is >= 45 and <= 47 ? SecondaryArms : NormalArms;

    /// <summary>A farmer animation frame with fitting arms.</summary>
    public static FarmerSprite.AnimationFrame Create(int frame, int milliseconds, bool flip) => new(frame, milliseconds, Arms(frame), flip);

    /// <summary>Like <see cref="Create"/>, but the farmer also turns the way the frame faces when it shows.</summary>
    public static FarmerSprite.AnimationFrame CreateTurning(int frame, int milliseconds, bool flip)
    {
        int facing = Facing(frame, flip);
        return Create(frame, milliseconds, flip).AddFrameAction(who => who.FacingDirection = facing);
    }
}
