using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Robots without a badge stop in front of the doors they cannot open instead of pushing against them.
/// </summary>
public class BadgeDoorPassageTests {
    private static readonly Vector3 Origin = new Vector3(7000f, 7000f, 0f);
    private readonly List<Object> created = new List<Object>();

    [TearDown]
    public void TearDown() {
        foreach (Object item in created) {
            if (item != null)
                Object.DestroyImmediate(item);
        }

        created.Clear();
    }

    [Test]
    public void OpenDoors_WholePathReachable() {
        RoomManager left = CreateRoom("Left", 0f, rightBadge: false, leftBadge: false);
        RoomManager right = CreateRoom("Right", 10f, rightBadge: false, leftBadge: false);
        List<RoomWaypoint> path = CreatePath(left, right);

        int last = BadgeDoorPassage.FindLastReachableIndex(path, BadgeDoorPassage.IsCrossingBlockedWithoutBadge);

        Assert.AreEqual(path.Count - 1, last);
    }

    [Test]
    public void BadgeDoor_StopsBeforeTheCrossing() {
        RoomManager left = CreateRoom("Left", 0f, rightBadge: true, leftBadge: false);
        RoomManager right = CreateRoom("Right", 10f, rightBadge: false, leftBadge: false);
        List<RoomWaypoint> path = CreatePath(left, right);

        int last = BadgeDoorPassage.FindLastReachableIndex(path, BadgeDoorPassage.IsCrossingBlockedWithoutBadge);

        Assert.AreEqual(1, last, "The Worker waits at the last waypoint of its own room, behind the badge door.");
        Assert.AreSame(left, path[last].parentRoom);
    }

    [Test]
    public void BadgeDoorOfTheNextRoom_AlsoBlocks() {
        RoomManager left = CreateRoom("Left", 0f, rightBadge: false, leftBadge: false);
        RoomManager right = CreateRoom("Right", 10f, rightBadge: false, leftBadge: true);
        List<RoomWaypoint> path = CreatePath(left, right);

        Assert.IsTrue(BadgeDoorPassage.IsCrossingBlockedWithoutBadge(path[1], path[2]));
        Assert.IsFalse(BadgeDoorPassage.IsCrossingBlockedWithoutBadge(path[0], path[1]), "Inside a room there is no door.");
    }

    [Test]
    public void BadgeDoor_DoesNotBlockTheOtherSide() {
        RoomManager left = CreateRoom("Left", 0f, rightBadge: false, leftBadge: true);
        RoomManager right = CreateRoom("Right", 10f, rightBadge: false, leftBadge: false);
        List<RoomWaypoint> path = CreatePath(left, right);

        int last = BadgeDoorPassage.FindLastReachableIndex(path, BadgeDoorPassage.IsCrossingBlockedWithoutBadge);

        Assert.AreEqual(path.Count - 1, last, "Only the door on the crossing side matters.");
    }

    [Test]
    public void EmptyPath_IsNotReachable() {
        Assert.AreEqual(-1, BadgeDoorPassage.FindLastReachableIndex(new List<RoomWaypoint>(), (a, b) => true));
    }

    // ---- Helpers ----

    /// <summary>A room of width 10 at <paramref name="x"/> with a left and a right door.</summary>
    private RoomManager CreateRoom(string name, float x, bool rightBadge, bool leftBadge) {
        GameObject roomObject = Track(new GameObject(name));
        roomObject.transform.position = Origin + new Vector3(x, 0f, 0f);
        RoomManager room = roomObject.AddComponent<RoomManager>();
        CreateDoor(room, Vector2.left, leftBadge);
        CreateDoor(room, Vector2.right, rightBadge);
        return room;
    }

    private void CreateDoor(RoomManager room, Vector2 side, bool requiresBadge) {
        GameObject doorObject = new GameObject(side == Vector2.left ? "LeftDoor" : "RightDoor");
        doorObject.transform.SetParent(room.transform, false);
        DoorController door = doorObject.AddComponent<DoorController>();
        door.roomManager = room;
        door.moveDirection = side;
        door.normalRequiresBadge = requiresBadge;
    }

    /// <summary>Center and right door of <paramref name="left"/>, then left door and center of <paramref name="right"/>.</summary>
    private List<RoomWaypoint> CreatePath(RoomManager left, RoomManager right) {
        return new List<RoomWaypoint> {
            CreateWaypoint(left, 0f, WaypointType.Center),
            CreateWaypoint(left, 4f, WaypointType.Door),
            CreateWaypoint(right, -4f, WaypointType.Door),
            CreateWaypoint(right, 0f, WaypointType.Center)
        };
    }

    private RoomWaypoint CreateWaypoint(RoomManager room, float localX, WaypointType type) {
        GameObject waypointObject = new GameObject(type + "Waypoint");
        waypointObject.transform.SetParent(room.transform, false);
        waypointObject.transform.localPosition = new Vector3(localX, 0f, 0f);
        RoomWaypoint waypoint = waypointObject.AddComponent<RoomWaypoint>();
        waypoint.type = type;
        waypoint.parentRoom = room;
        return waypoint;
    }

    private GameObject Track(GameObject gameObject) {
        created.Add(gameObject);
        return gameObject;
    }
}
