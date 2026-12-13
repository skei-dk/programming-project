using UnityEngine;
using UnityEngine.Tilemaps;

// Auto-connecting brick tile: automatically picks middle, left-edge, right-edge,
// or standalone/stacked pillar sprites based on neighbouring brick tiles.
[CreateAssetMenu(fileName = "DungeonBrick_Auto", menuName = "Tiles/Auto Brick Tile")]
public class AutoBrickTile : Tile
{
    [Header("Auto-tiling sprites")]
    // middleSprite: bricks on both left and right (brick_1).
    public Sprite middleSprite;
    // leftEdgeSprite: open on the left, brick on the right (brick_2).
    public Sprite leftEdgeSprite;
    // rightEdgeSprite: brick on the left, open on the right (brick_3).
    public Sprite rightEdgeSprite;
    // singleSprite: open on both left and right, top exposed (brick_4).
    public Sprite singleSprite;
    // pillarSprite: open on both left and right, tile directly above (brick_5).
    public Sprite pillarSprite;

    public override void RefreshTile(Vector3Int position, ITilemap tilemap)
    {
        base.RefreshTile(position, tilemap);
        RefreshNeighbor(position + Vector3Int.left, tilemap);
        RefreshNeighbor(position + Vector3Int.right, tilemap);
        RefreshNeighbor(position + Vector3Int.up, tilemap);
        RefreshNeighbor(position + Vector3Int.down, tilemap);
    }

    void RefreshNeighbor(Vector3Int pos, ITilemap tilemap)
    {
        if (tilemap.GetTile(pos) == this)
            tilemap.RefreshTile(pos);
    }

    public override void GetTileData(Vector3Int position, ITilemap tilemap, ref TileData tileData)
    {
        base.GetTileData(position, tilemap, ref tileData);

        bool hasLeft = tilemap.GetTile(position + Vector3Int.left) == this;
        bool hasRight = tilemap.GetTile(position + Vector3Int.right) == this;
        bool hasTop = tilemap.GetTile(position + Vector3Int.up) != null;

        Sprite chosen;
        if (hasLeft && hasRight) chosen = middleSprite;
        else if (!hasLeft && hasRight) chosen = leftEdgeSprite;
        else if (hasLeft && !hasRight) chosen = rightEdgeSprite;
        else chosen = hasTop && pillarSprite != null ? pillarSprite : singleSprite;

        if (chosen != null)
            tileData.sprite = chosen;
    }
}
