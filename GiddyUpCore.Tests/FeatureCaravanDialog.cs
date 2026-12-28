using System.Collections;
using DevTools.Testing;
using GiddyUp;
using GiddyUpCaravan.Harmony;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace GiddyUpCore.Tests;

[TestFixture(TestType.Playing)]
public class FeatureCaravanDialog : RiderAndMountTest
{
    private Dialog_FormCaravan? _dialog;

    private float Hungry => _mount.needs.food.PercentageThreshHungry - 0.01f;
    private float UrgentlyHungry => _mount.needs.food.PercentageThreshUrgentlyHungry - 0.01f;

    protected override Faction FactionOfPawns => Faction.OfPlayer;

    [Test]
    public IEnumerator FitMountGetsRiderAddedBeforeIt()
    {
        yield return Select(_rider, _mount);
        Expect.AreEqual(_mount, _riderData.ReservedMount);
        Expect.AreEqual(_rider, _mountData.ReservedBy);
    }

    [Test]
    public IEnumerator FitMountGetsRiderAddedAfterIt()
    {
        yield return Select(_mount, _rider);
        Expect.AreEqual(_mount, _riderData.ReservedMount);
        Expect.AreEqual(_rider, _mountData.ReservedBy);
    }

    [Test]
    public IEnumerator UnfitMountGetsNoRiderAddedBeforeIt()
    {
        _mount.needs.food.CurLevelPercentage = UrgentlyHungry;
        yield return Select(_rider, _mount);
        Expect.IsNull(_riderData.ReservedMount);
        Expect.IsNull(_mountData.ReservedBy);
    }

    [Test]
    public IEnumerator UnfitMountGetsNoRiderAddedAfterIt()
    {
        _mount.needs.food.CurLevelPercentage = UrgentlyHungry;
        yield return Select(_mount, _rider);
        Expect.IsNull(_riderData.ReservedMount);
        Expect.IsNull(_mountData.ReservedBy);
    }

    [Test]
    public IEnumerator HungryMountStillGetsRider()
    {
        _mount.needs.food.CurLevelPercentage = Hungry;
        yield return Select(_rider, _mount);
        Expect.AreEqual(_mount, _riderData.ReservedMount);
    }

    [Test]
    public IEnumerator UnfitMountKeepsRiderInReformedCaravan()
    {
        _mount.needs.food.CurLevelPercentage = UrgentlyHungry;
        OpenDialog(reform: true);
        yield return Select(_rider, _mount);
        Expect.AreEqual(_mount, _riderData.ReservedMount);
        ExpectNoWarning();
    }

    [Test]
    public void WarnsAboutConditionOfMount()
    {
        OpenDialog();
        _mount.needs.food.CurLevelPercentage = 1f;
        _mount.needs.rest.CurLevelPercentage = 1f;
        ExpectNoWarning();

        _mount.needs.food.CurLevelPercentage = Hungry;
        ExpectWarning(HungerCategory.Hungry.GetLabel(), HungerCategory.Hungry.GetLabel());

        _mount.needs.food.CurLevelPercentage = UrgentlyHungry;
        ExpectWarning("GU_Car_Unfit".Translate(), HungerCategory.UrgentlyHungry.GetLabel());

        _mount.needs.food.CurLevelPercentage = 1f;
        _mount.needs.rest.CurLevelPercentage = 0.2f;
        ExpectWarning(RestCategory.Tired.GetLabel(), RestCategory.Tired.GetLabel());

        _mount.needs.rest.CurLevelPercentage = 0.1f;
        ExpectWarning("GU_Car_Unfit".Translate(), RestCategory.VeryTired.GetLabel());

        _mount.needs.rest.CurLevelPercentage = 1f;
        var injury = HediffMaker.MakeHediff(HediffDefOf.Cut, _mount, _mount.RaceProps.body.corePart);
        injury.Severity = 25f * _mount.HealthScale; // Takes a third of the summary health
        _mount.health.AddHediff(injury);
        Expect.IsFalse(_mount.Dead);
        ExpectWarning("GU_Car_Unfit".Translate(), "Health".Translate());
    }

    [TearDown]
    public void CloseDialog()
    {
        _dialog?.Close(false);
        _dialog = null;
    }

    /// <summary>
    /// Adds the pawns to the caravan one after the other, as a player would.
    /// </summary>
    private IEnumerator Select(params Pawn[] pawns)
    {
        if (_dialog == null)
            OpenDialog();
        foreach (var pawn in pawns)
        {
            var row = _dialog!.transferables.First(x => x.AnyThing == pawn);
            Expect.AreEqual(0, row.CountToTransfer, $"{pawn.LabelShortCap} was already selected");
            row.AdjustTo(1);
            for (var i = 0; i < 5; i++)
                yield return null;
            Expect.IsTrue(pawn.GetExtendedPawnData().selectedForCaravan, $"The row of {pawn.LabelShortCap} wasn't drawn");
        }
    }

    private void OpenDialog(bool reform = false)
    {
        _mount.health.Reset(); // An old animal can come with an illness
        _dialog = new Dialog_FormCaravan(Find.CurrentMap, reform);
        Find.WindowStack.Add(_dialog);
        // It hides itself at first, for the player to choose a route
        Find.WorldRoutePlanner.Stop();
        CameraJumper.TryHideWorld();
        Find.WindowStack.Add(_dialog);
        foreach (var row in _dialog.transferables)
            row.AdjustTo(0);
    }

    private void ExpectNoWarning() =>
        Expect.IsFalse(Patch_TransferableOneWayWidget.TryGetConditionWarning(_mount, out _, out var tooltip, out _), tooltip);

    private void ExpectWarning(string label, string cause)
    {
        Expect.IsTrue(Patch_TransferableOneWayWidget.TryGetConditionWarning(_mount, out var actual, out var tooltip, out _),
            $"No warning for: {cause}");
        Expect.AreEqual(label, actual);
        Expect.IsTrue(tooltip.Contains(cause), tooltip);
    }
}
