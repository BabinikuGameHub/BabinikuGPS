using BabinikuGPS.Core;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class KumirCharacterAbility : CharacterAbility
{
    public override double CalculatePValue(double pValue)
    {
        double AdditionValue = 0;

        if (_level == 1)
        {
            AdditionValue += EconomyConfig.Default.kumirPBonusLv1;
        }
        else if (_level == 2)
        {
            AdditionValue += EconomyConfig.Default.kumirPBonusLv2;
        }
        else if (_level == 3)
        {
            AdditionValue += EconomyConfig.Default.kumirPBonusLv3;
        }

        return pValue + AdditionValue;
    }
}
