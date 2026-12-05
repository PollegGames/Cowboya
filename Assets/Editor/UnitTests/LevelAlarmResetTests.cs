using System.Reflection;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Lot 7 (A_Corriger #20): the factory alarm comes back to normal on every new
/// level and still escalates normally inside the level. A run-wide morality of
/// -10 or less is the only carried-over state allowed to raise it (on camera sight).
/// </summary>
public class LevelAlarmResetTests {
    private FactoryAlarmStatus alarmStatus;
    private FactoryManager factoryManager;
    private RoomManager room;
    private SecurityCamera securityCamera;
    private RobotStateController playerController;
    private Transform playerHead;

    [SetUp]
    public void SetUp() {
        alarmStatus = ScriptableObject.CreateInstance<FactoryAlarmStatus>();
        factoryManager = new GameObject("FactoryManager").AddComponent<FactoryManager>();
        factoryManager.factoryAlarmStatus = alarmStatus;

        var player = new GameObject("Player");
        playerHead = new GameObject("Head").transform;
        playerHead.SetParent(player.transform);
        playerController = player.AddComponent<RobotStateController>();
        playerController.Stats = new RobotStats();

        room = new GameObject("Room").AddComponent<RoomManager>();
        var cameraGo = new GameObject("SecurityCamera");
        cameraGo.transform.SetParent(room.transform);
        new GameObject("CameraHead").transform.SetParent(cameraGo.transform);
        securityCamera = cameraGo.AddComponent<SecurityCamera>();
        securityCamera.roomManager = room;
    }

    [TearDown]
    public void TearDown() {
        Object.DestroyImmediate(securityCamera.gameObject);
        Object.DestroyImmediate(room.gameObject);
        Object.DestroyImmediate(playerController.gameObject);
        Object.DestroyImmediate(factoryManager.gameObject);
        Object.DestroyImmediate(alarmStatus);
    }

    [Test]
    public void NewLevel_PlayerAboveMoralityThreshold_PassingCamera_KeepsAlarmNormal() {
        // Previous level: the player killed robots and the alarm went off.
        alarmStatus.CurrentAlarmState = AlarmState.Wanted;
        playerController.Stats.Morality = -9f;

        StartNewLevel();
        Assert.AreEqual(AlarmState.Normal, alarmStatus.CurrentAlarmState);

        PlayerEntersCameraZone();

        Assert.AreEqual(AlarmState.Normal, alarmStatus.CurrentAlarmState,
            "The alarm of the previous level must not come back on a new level.");
    }

    [Test]
    public void NewLevel_PlayerAtMoralityThreshold_PassingCamera_TriggersAlarm() {
        // Design: run-wide morality <= -10 makes every camera raise the alarm on sight,
        // even on a fresh level where the alarm started back at Normal.
        alarmStatus.CurrentAlarmState = AlarmState.Wanted;
        playerController.Stats.Morality = -10f;

        StartNewLevel();
        Assert.AreEqual(AlarmState.Normal, alarmStatus.CurrentAlarmState);

        PlayerEntersCameraZone();

        Assert.AreEqual(AlarmState.Wanted, alarmStatus.CurrentAlarmState);
    }

    [Test]
    public void NewLevel_KillingARobot_StillTriggersAlarm() {
        alarmStatus.CurrentAlarmState = AlarmState.Wanted;
        StartNewLevel();
        Assert.AreEqual(AlarmState.Normal, alarmStatus.CurrentAlarmState);

        factoryManager.OnRobotKilled();

        Assert.AreEqual(AlarmState.Wanted, alarmStatus.CurrentAlarmState);
    }

    [Test]
    public void NewLevel_RoomThreatFromCamera_StillTriggersAlarm() {
        alarmStatus.CurrentAlarmState = AlarmState.Lockdown;
        StartNewLevel();

        room.RaiseRoomThreat(AlarmState.Wanted, RoomThreatSource.SecurityCamera, Vector3.one);

        Assert.AreEqual(AlarmState.Wanted, alarmStatus.CurrentAlarmState);
        Assert.AreEqual(Vector3.one, alarmStatus.LastPlayerPosition);
    }

    private void StartNewLevel() {
        var victorySetup = ScriptableObject.CreateInstance<VictorySetup>();
        factoryManager.InitializeStatic(victorySetup, null);
        factoryManager.SetPlayerInstanceHead(playerController.gameObject, playerHead);
        room.InitializeStatic(factoryManager, playerHead);
    }

    private void PlayerEntersCameraZone() {
        typeof(SecurityCamera)
            .GetMethod("OnPlayerEnterZone", BindingFlags.NonPublic | BindingFlags.Instance)
            .Invoke(securityCamera, new object[] { null });
    }
}
