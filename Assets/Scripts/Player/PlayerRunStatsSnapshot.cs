using System;
using System.Collections.Generic;

/// <summary>
/// Plain copy of <see cref="PlayerRunStats"/> written in the run checkpoint, so Continue restores the run
/// after the game was closed.
/// </summary>
[Serializable]
public class PlayerRunStatsSnapshot
{
    public bool HasValues;
    public float CurrentHealth;
    public float CurrentEnergy;
    public float MaxHealth;
    public float MaxEnergy;
    public float EnergyRechargeRate;
    public int AttackDamage = 5;
    public float Morality;
    public float MaxHealthBonus;
    public float MaxEnergyBonus;
    public float EnergyRechargeBonus;
    public int AttackDamageBonus;
    public int RobotsSaved;
    public int RobotsKilled;
    public int BossesKilled;
    public int Gears;
    public List<int> BodyModifications = new List<int>();
}
