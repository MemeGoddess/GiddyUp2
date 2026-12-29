using System.Collections;
using DevTools.Testing;
using DevTools.Testing.Utils;
using GiddyUp;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace GiddyUpCore.Tests;

[TestFixture(TestType.Playing)]
public class FeatureCaravanMounts : RiderAndMountTest
{
    protected override Faction FactionOfPawns => Faction.OfPlayer;

    [Test]
    public IEnumerator UnfitMountIsLedInsteadOfLeftBehind()
    {
        FormCaravanWithMount();
        var lord = _rider.GetLord();
        try
        {
            yield return new WaitUntilTimeout(() =>
            {
                // Too hungry to be ridden, and grazing on the way must not change that
                _mount.needs.food.CurLevel = _mount.needs.food.MaxLevel * 0.02f;
                return lord.CurLordToil is LordToil_PrepareCaravan_Leave;
            }, GenDate.TicksPerHour * 5);

            Expect.IsTrue(GatherAnimalsAndSlavesForCaravanUtility.IsRopedByCaravanPawn(_mount),
                "The caravan set out while its mount was neither ridden nor led");
            Expect.IsNull(_riderData.ReservedMount);
            Expect.IsNull(_mountData.ReservedBy);
        }
        finally
        {
            StopCaravan();
        }
    }

    [Test]
    public IEnumerator CaravanWaitsForHandlerToFinishWithMount()
    {
        FormCaravanWithMount();
        var map = _mount.Map;
        var handler = TestPawns.Worker.Spawn();
        var releaseAt = Find.TickManager.TicksGame + GenDate.TicksPerHour * 2;
        try
        {
            // Nobody can mount an animal that a handler has reserved, to milk or train it for example
            yield return new WaitUntilTimeout(() =>
            {
                if (handler.CurJobDef != JobDefOf.Wait)
                    handler.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Wait, GenDate.TicksPerDay), JobCondition.InterruptForced);
                if (!map.reservationManager.ReservedBy(_mount, handler))
                    map.reservationManager.Reserve(handler, handler.CurJob, _mount);
                return Find.TickManager.TicksGame >= releaseAt;
            }, GenDate.TicksPerHour * 3);
            handler.Destroy();

            yield return new WaitUntilTimeout(_rider.IsMounted, GenDate.TicksPerHour * 3);
            ValidateIsMounted(checkReservations: true);
        }
        finally
        {
            StopCaravan();
            if (!handler.Destroyed)
                handler.Destroy();
        }
    }

    [Test]
    public IEnumerator RiderStaysMountedWhenDutiesAreHandedOutAgain()
    {
        FormCaravanWithMount();
        var lord = _rider.GetLord();
        try
        {
            yield return new WaitUntilTimeout(_rider.IsMounted, GenDate.TicksPerHour * 5);

            // Happens whenever a pawn joins the caravan
            lord.CurLordToil.UpdateAllDuties();
            yield return new WaitTicks(30);
            ValidateIsMounted(checkReservations: true);
        }
        finally
        {
            StopCaravan();
        }
    }

    [Test]
    public IEnumerator CaravanLeavesWithUnfitMountFromPen()
    {
        var pen = BuildPen();
        FormCaravanWithMount();
        try
        {
            yield return new WaitUntilTimeout(() =>
            {
                _mount.needs.food.CurLevel = _mount.needs.food.MaxLevel * 0.02f;
                return _rider.IsCaravanMember();
            }, GenDate.TicksPerHour * 10);
            Expect.IsTrue(_mount.IsCaravanMember());
        }
        finally
        {
            StopCaravan();
            pen.ForEach(wall => wall.Destroy());
        }
    }

    [Test]
    public IEnumerator CaravanLeavesWithRiderAndLedAnimalFromPen()
    {
        var pen = BuildPen();
        var packAnimal = PawnGenerator.GeneratePawn(AnimalKind, Faction.OfPlayer);
        GenSpawn.Spawn(packAnimal, _mount.Position, _mount.Map);
        FormCaravanWithMount(packAnimal);
        try
        {
            yield return new WaitUntilTimeout(_rider.IsCaravanMember, GenDate.TicksPerHour * 10);
            Expect.IsTrue(_mount.IsCaravanMember());
            Expect.IsTrue(packAnimal.IsCaravanMember());
        }
        finally
        {
            StopCaravan();
            packAnimal.Destroy();
            pen.ForEach(wall => wall.Destroy());
        }
    }

    [Test]
    public IEnumerator MountThatTiresOnTheWayStillFollows()
    {
        var pen = BuildPen();
        pen.Add(GenSpawn.Spawn(ThingMaker.MakeThing(ThingDef.Named("PenMarker"), ThingDefOf.WoodLog), _mount.Position, _mount.Map));
        pen.Last().SetFaction(Faction.OfPlayer);
        FormCaravanWithMount();
        try
        {
            yield return new WaitUntilTimeout(_rider.IsMounted, GenDate.TicksPerHour * 5);

            // The rider gets off, to eat for example. The mount waits for them, but not when it's this hungry
            yield return new WaitUntilTimeout(() => !pen[0].OccupiedRect().ExpandedBy(8).Contains(_rider.Position), GenDate.TicksPerHour * 5);
            var otherHorse = PawnGenerator.GeneratePawn(AnimalKind, Faction.OfPlayer);
            GenSpawn.Spawn(otherHorse, _rider.Position, _rider.Map);
            var usablePen = AnimalPenUtility.GetPenAnimalShouldBeTakenTo(_rider, otherHorse, out _, true);
            otherHorse.Destroy();
            Expect.IsNotNull(usablePen, "The test has no pen to take a horse to");
            _mount.needs.food.CurLevel = _mount.needs.food.MaxLevel * 0.02f;
            _mount.jobs.EndCurrentJob(JobCondition.InterruptForced);
            yield return new WaitTicks(90);
            Expect.IsFalse(_mount.IsRoped(), "The mount was tied up on the way out");
            Expect.IsFalse(_rider.jobs.AllJobs().Any(job => job.def == JobDefOf.RopeToPen), "The rider is taking the mount back to a pen");

            yield return new WaitUntilTimeout(() =>
            {
                _mount.needs.food.CurLevel = _mount.needs.food.MaxLevel * 0.02f;
                return _rider.IsCaravanMember();
            }, GenDate.TicksPerHour * 10);
            Expect.IsTrue(_mount.IsCaravanMember());
        }
        finally
        {
            StopCaravan();
            pen.ForEach(thing => thing.Destroy());
        }
    }

    /// <summary>
    /// Walls the mount in. Horses can't open doors by themselves, so it has to be ridden or led out.
    /// </summary>
    private List<Thing> BuildPen()
    {
        var pen = CellRect.CenteredOn(_mount.Position, 3);
        return pen.EdgeCells.Select(cell =>
        {
            var def = cell == new IntVec3(pen.minX, 0, pen.CenterCell.z) ? ThingDefOf.Door : ThingDefOf.Wall;
            var thing = ThingMaker.MakeThing(def, ThingDefOf.Steel);
            thing.SetFaction(Faction.OfPlayer);
            return GenSpawn.Spawn(thing, cell, _mount.Map);
        }).ToList();
    }

    private void FormCaravanWithMount(params Pawn[] others)
    {
        _riderData.ReservedMount = _mount;
        _mountData.ReservedBy = _rider;

        var map = Find.CurrentMap;
        CaravanFormingUtility.StartFormingCaravan([_rider, _mount, .. others], [], Faction.OfPlayer, [],
            map.Center, map.AllCells.MaxBy(x => (x - map.Center).LengthManhattan), map.Tile, PlanetTile.Invalid);
    }

    private void StopCaravan()
    {
        if (_rider.GetCaravan() is { } departed)
        {
            departed.RemoveAllPawns();
            departed.Destroy();
        }

        var map = Find.CurrentMap;
        if (map.lordManager.TryGetLordByJob(Faction.OfPlayer, out LordJob_FormAndSendCaravan caravan))
            map.lordManager.RemoveLord(caravan.lord);
    }
}
