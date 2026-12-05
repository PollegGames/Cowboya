using System.Reflection;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Lot 7 (A_Corriger #20): the factory alarm must come back to normal on every
/// new level and must not be re-triggered by state carried over from the
/// previous level, while still escalating normally inside the level.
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
    public void NewLevel_PlayerWithLowRunMorality_PassingCamera_KeepsAlarmNormal() {
        // Previous level: the player killed robots and the alarm went off.
        alarmStatus.CurrentAlarmState = AlarmState.Wanted;
        playerController.Stats.Morality = -10f; // run-wide morality survives the level change

        StartNewLevel();
        Assert.AreEqual(AlarmState.Normal, alarmStatus.CurrentAlarmState);

        PlayerEntersCameraZone();

        Assert.AreEqual(AlarmState.Normal, alarmStatus.CurrentAlarmState,
            "A camera must not re-trigger the alarm on a new level only because of the run morality.");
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
