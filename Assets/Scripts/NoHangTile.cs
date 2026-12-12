using UnityEngine;
using UnityEngine.Tilemaps;

// A tile you can grapple and pull toward, but cannot wall-hang on (the player falls when the pull ends).
[CreateAssetMenu(fileName = "NoHangBlock", menuName = "Tiles/No-Hang Block")]
public class NoHangTile : Tile
{
    // allowWallHang: if false, GrappleHook skips WallHang attachment when reaching this tile.
    public bool allowWallHang = false;
}
