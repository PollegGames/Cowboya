using NUnit.Framework;
using UnityEngine;

public class CollectorTargetRetryPolicyTests
{
    private const int TargetId = 42;
    private const int Generation = 3;

    private static CollectorTargetRetryPolicy CreatePolicy()
    {
        return new CollectorTargetRetryPolicy(maxFailedAttempts: 2, retryDelay: 30f, movedDistanceToRetry: 1.5f);
    }

    [Test]
    public void FirstFailure_DoesNotParkTheCorpse()
    {
        CollectorTargetRetryPolicy policy = CreatePolicy();

        Assert.IsFalse(policy.RegisterFailure(TargetId, Generation, Vector2.zero, now: 10f));
        Assert.IsFalse(policy.IsParked(TargetId, Generation, Vector2.zero, now: 10f));
        Assert.AreEqual(1, policy.GetFailedAttempts(TargetId, Generation));
    }

    [Test]
    public void SecondFailure_ParksTheCorpseUntilTheDelayElapses()
    {
        CollectorTargetRetryPolicy policy = CreatePolicy();
        policy.RegisterFailure(TargetId, Generation, Vector2.zero, now: 10f);

        Assert.IsTrue(policy.RegisterFailure(TargetId, Generation, Vector2.zero, now: 20f));
        Assert.IsTrue(policy.IsParked(TargetId, Generation, Vector2.zero, now: 20f));
        Assert.IsTrue(policy.IsParked(TargetId, Generation, new Vector2(0.5f, 0f), now: 49.9f));
        Assert.IsFalse(policy.IsParked(TargetId, Generation, Vector2.zero, now: 50f));
    }

    [Test]
    public void RetryAfterDelay_ThatFailsAgain_ParksImmediately()
    {
        CollectorTargetRetryPolicy policy = CreatePolicy();
        policy.RegisterFailure(TargetId, Generation, Vector2.zero, now: 0f);
        policy.RegisterFailure(TargetId, Generation, Vector2.zero, now: 1f);
        Assert.IsFalse(policy.IsParked(TargetId, Generation, Vector2.zero, now: 40f));

        Assert.IsTrue(policy.RegisterFailure(TargetId, Generation, Vector2.zero, now: 45f));
        Assert.IsTrue(policy.IsParked(TargetId, Generation, Vector2.zero, now: 46f));
    }

    [Test]
    public void ParkedCorpseThatMoved_GetsFreshAttempts()
    {
        CollectorTargetRetryPolicy policy = CreatePolicy();
        policy.RegisterFailure(TargetId, Generation, Vector2.zero, now: 0f);
        policy.RegisterFailure(TargetId, Generation, Vector2.zero, now: 1f);

        Assert.IsFalse(policy.IsParked(TargetId, Generation, new Vector2(0f, -2f), now: 2f));
        Assert.AreEqual(0, policy.GetFailedAttempts(TargetId, Generation));
        Assert.IsFalse(policy.RegisterFailure(TargetId, Generation, new Vector2(0f, -2f), now: 3f));
    }

    [Test]
    public void NewDeathGeneration_IsNotParkedByThePreviousLife()
    {
        CollectorTargetRetryPolicy policy = CreatePolicy();
        policy.RegisterFailure(TargetId, Generation, Vector2.zero, now: 0f);
        policy.RegisterFailure(TargetId, Generation, Vector2.zero, now: 1f);

        Assert.IsFalse(policy.IsParked(TargetId, Generation + 1, Vector2.zero, now: 2f));
        Assert.IsFalse(policy.RegisterFailure(TargetId, Generation + 1, Vector2.zero, now: 3f));
    }

    [Test]
    public void Forget_ClearsTheCorpseRecord()
    {
        CollectorTargetRetryPolicy policy = CreatePolicy();
        policy.RegisterFailure(TargetId, Generation, Vector2.zero, now: 0f);
        policy.RegisterFailure(TargetId, Generation, Vector2.zero, now: 1f);

        policy.Forget(TargetId);

        Assert.IsFalse(policy.IsParked(TargetId, Generation, Vector2.zero, now: 2f));
        Assert.AreEqual(0, policy.TrackedTargetCount);
    }

    [Test]
    public void SpawnRobotCollector_DefaultsSetACorpseAsideAfterTwoFailures()
    {
        GameObject machine = new GameObject("Collector Machine");
        try
        {
            SpawnRobotCollectorController controller = machine.AddComponent<SpawnRobotCollectorController>();
            CollectorTargetRetryPolicy policy = controller.RetryPolicy;

            Assert.AreEqual(2, policy.MaxFailedAttempts);
            Assert.AreEqual(30f, policy.RetryDelay);
            Assert.AreEqual(1.5f, policy.MovedDistanceToRetry);
        }
        finally
        {
            Object.DestroyImmediate(machine);
        }
    }
}
