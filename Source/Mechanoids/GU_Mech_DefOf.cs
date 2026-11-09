using GiddyUpCore.Compatibility;
using RimWorld;
using Verse;

namespace GiddyUpMechanoids
{
    [DefOf]
    public static class GU_Mech_DefOf
    {
        [MayRequireAnyOf(CompatibilityLoader.WhatTheHackIDsCSV)]
        public static HediffDef GU_Mech_GiddyUpModule;
        [MayRequireAnyOf(CompatibilityLoader.WhatTheHackIDsCSV)]
        public static RecipeDef GU_Mech_InstallGiddyUpModule;
    }
}
