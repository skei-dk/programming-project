using UnityEngine;
using UnityEngine.Tilemaps;

// Underground fill tile that deterministically mixes a plain base sprite (ground_1)
// with scattered decorative variants (pebbles, bones, skulls) based on cell coordinates.
[CreateAssetMenu(fileName = "DungeonGround_Auto", menuName = "Tiles/Random Ground Tile")]
public class RandomGroundTile : Tile
{
    [Header("Randomization")]
    // decorChance: probability (0..1) that a cell shows one of decorSprites instead of the plain base sprite.
    [Range(0f, 1f)] public float decorChance = 0.25f;
    // decorSprites: decorative variants (add common sprites multiple times to weight them higher than rare ones).
    public Sprite[] decorSprites;

    public override void GetTileData(Vector3Int position, ITilemap tilemap, ref TileData tileData)
    {
        base.GetTileData(position, tilemap, ref tileData);

        if (decorSprites == null || decorSprites.Length == 0 || decorChance <= 0f)
            return;

        unchecked
        {
            uint h = (uint)(position.x * 374761393 + position.y * 668265263);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;

            float roll = (h & 0xFFFFu) / 65535f;
            if (roll < decorChance)
            {
                Sprite variant = decorSprites[(h >> 16) % (uint)decorSprites.Length];
                if (variant != null)
                    tileData.sprite = variant;
            }
        }
    }
}
