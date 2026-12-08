using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Checks the authored laboratory scene: every lift door that leads to a laboratory room must be
/// gated by that room, so a room hidden for the run is never reachable through an open door.
/// </summary>
public class LaboratorySceneDoorTests {
    private const string ScenePath = "Assets/Scenes/Level_Laboratory.unity";
    private const float SameRowTolerance = 3f;

    [Test]
    public void LaboratoryScene_EveryLiftDoorToALabRoomIsGatedByThatRoom() {
        Scene scene = SceneManager.GetSceneByPath(ScenePath);
        bool sceneWasAlreadyLoaded = scene.IsValid() && scene.isLoaded;
        if (!sceneWasAlreadyLoaded) {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
        }

        try {
            var labRooms = new List<LaboratoryRoom>();
            var connectors = new List<RoomManager>();
            foreach (GameObject root in scene.GetRootGameObjects()) {
                foreach (RoomManager room in root.GetComponentsInChildren<RoomManager>(true)) {
                    LaboratoryRoom labRoom = room.GetComponent<LaboratoryRoom>();
                    if (labRoom != null) {
                        labRooms.Add(labRoom);
                    }
                    else {
                        connectors.Add(room);
                    }
                }
            }

            Assert.AreEqual(4, labRooms.Count, "Level_Laboratory should hold the four laboratory rooms.");

            int checkedDoors = 0;
            foreach (RoomManager connector in connectors) {
                foreach (LaboratoryRoom labRoom in labRooms) {
                    Vector3 offset = labRoom.transform.position - connector.transform.position;
                    if (Mathf.Abs(offset.y) > SameRowTolerance) {
                        continue;
                    }

                    if (!IsNearestOnItsSide(connector, labRoom, labRooms)) {
                        continue;
                    }

                    bool roomIsOnLeft = offset.x < 0f;
                    LaboratoryPassageGate gate = connector.GetComponent<LaboratoryPassageGate>();
                    Assert.IsNotNull(gate, $"'{connector.name}' leads to room {labRoom.RoomId} but has no LaboratoryPassageGate.");

                    var so = new UnityEditor.SerializedObject(gate);
                    string side = roomIsOnLeft ? "Left" : "Right";
                    Assert.IsTrue(so.FindProperty($"gate{side}Door").boolValue, $"'{connector.name}' {side.ToLower()} door is not gated.");
                    Assert.AreEqual(
                        (int)labRoom.RoomId,
                        so.FindProperty($"{side.ToLower()}Room").enumValueIndex,
                        $"'{connector.name}' {side.ToLower()} door should be gated by room {labRoom.RoomId}.");
                    checkedDoors++;
                }
            }

            Assert.AreEqual(4, checkedDoors, "Each laboratory room should be reached through exactly one gated lift door.");
        }
        finally {
            if (!sceneWasAlreadyLoaded && scene.IsValid() && scene.isLoaded) {
                EditorSceneManager.CloseScene(scene, removeScene: true);
            }
        }
    }

    private static bool IsNearestOnItsSide(RoomManager connector, LaboratoryRoom candidate, List<LaboratoryRoom> labRooms) {
        Vector3 origin = connector.transform.position;
        float side = Mathf.Sign(candidate.transform.position.x - origin.x);
        float distance = Mathf.Abs(candidate.transform.position.x - origin.x);
        foreach (LaboratoryRoom other in labRooms) {
            Vector3 offset = other.transform.position - origin;
            if (other == candidate || Mathf.Abs(offset.y) > SameRowTolerance || Mathf.Sign(offset.x) != side) {
                continue;
            }

            if (Mathf.Abs(offset.x) < distance) {
                return false;
            }
        }

        return true;
    }
}
