namespace Crystal.Native;

public static class CompanionPetPresentation
{
    public static bool IsPet(Actor actor) => actor.AI == 64 && actor.MasterObjectId != 0;
    public static float Scale(Actor actor) => IsPet(actor) ? .75f : 1f;
}
