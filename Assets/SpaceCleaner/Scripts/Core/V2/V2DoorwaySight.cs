namespace SpaceCleaner.Core.V2
{
    /// <summary>
    /// What can be seen from inside the ship. The V2.4 hall has no windows, so space shows only through the outer end of the
    /// airlock corridor. Ship space: hall z 0..length, corridor z -corridorLength..0, the opening at z = -corridorLength.
    /// Conservative: it may keep something the player cannot see, never the other way round.
    /// </summary>
    public readonly struct V2DoorwaySight
    {
        /// <summary>The opening is taken a little larger than it is.</summary>
        public const float Margin = 0.1f;

        /// <summary>Closer to the opening than this the sides are ignored: everything is drawn.</summary>
        public const float MinDepth = 0.5f;

        private readonly float _cx, _cy, _cz, _depth, _w, _h, _plane;

        /// <summary>The camera stands in the hall or in the corridor: only then does the doorway limit the view.</summary>
        public readonly bool Limited;

        public V2DoorwaySight(float camX, float camY, float camZ, float hallHalfWidth, float hallHeight, float hallLength,
            float corridorHalfWidth, float corridorHeight, float corridorLength)
        {
            _cx = camX;
            _cy = camY;
            _cz = camZ;
            _plane = -corridorLength;
            _depth = camZ - _plane;
            _w = corridorHalfWidth + Margin;
            _h = corridorHeight + Margin;
            bool hall = camX > -hallHalfWidth && camX < hallHalfWidth && camY > 0f && camY < hallHeight && camZ >= 0f && camZ < hallLength;
            bool corridor = camX > -corridorHalfWidth && camX < corridorHalfWidth && camY > 0f && camY < corridorHeight && camZ < 0f && _depth > MinDepth;
            Limited = hall || corridor;
        }

        /// <summary>Can any part of the box (ship space) show through the opening?</summary>
        public bool MayShow(float minX, float minY, float minZ, float maxX, float maxY, float maxZ)
        {
            if (!Limited)
            {
                return true;
            }

            if (minZ >= _plane)
            {
                return false; // beside or behind the ship's rooms, never beyond the opening
            }

            if (maxZ > _plane)
            {
                maxZ = _plane;
            }

            return Side(maxX - _cx, _w + _cx, minZ, maxZ) && Side(_cx - minX, _w - _cx, minZ, maxZ)
                && Side(maxY - _cy, Margin + _cy, minZ, maxZ) && Side(_cy - minY, _h - _cy, minZ, maxZ);
        }

        /// <summary>One edge of the opening: <paramref name="reach"/> is the box's furthest point towards the inner side of the edge,
        /// <paramref name="room"/> the distance from the camera to the edge. Linear in depth, so one end of the box decides.</summary>
        private bool Side(float reach, float room, float minZ, float maxZ)
        {
            float z = room >= 0f ? minZ : maxZ;
            return reach * _depth + room * (_cz - z) >= 0f;
        }
    }
}
