using NUnit.Framework;
using UnityEngine;

public class PositionTriggerZoneScaleTests {
    [Test]
    public void ZoneFollowsTheRoomScale() {
        var room = new GameObject("ScaledRoom");
        try {
            room.transform.localScale = new Vector3(1.6f, 1f, 1.6f);
            var zoneObject = new GameObject("DoorZone");
            zoneObject.transform.SetParent(room.transform, false);
            zoneObject.transform.localPosition = new Vector3(10f, 0f, 0f);
            PositionTriggerZone zone = zoneObject.AddComponent<PositionTriggerZone>();
            zone.zoneSize = new Vector2(8f, 10f);
            zone.offset = new Vector2(1f, 2f);

            Assert.AreEqual(new Vector2(12.8f, 10f), zone.WorldSize);
            Assert.AreEqual(16f + 1.6f, zone.WorldCenter.x, 1e-4f);
            Assert.AreEqual(2f, zone.WorldCenter.y, 1e-4f);
        }
        finally {
            Object.DestroyImmediate(room);
        }
    }
}
