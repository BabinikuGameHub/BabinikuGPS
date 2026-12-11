using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using BabinikuGPS.Core;

public class SarukoCharacterAbility : CharacterAbility
{
    public override double CalculateXValue(double xValue)
    {
        return xValue * CharacterAbilityBalanceLogic.GetSarukoMultiplier(_level, EconomyConfig.Default);
    }
}
