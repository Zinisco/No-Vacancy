
public static class GuestBehaviorTraitUtility
{
    public static string GetDisplayName(GuestBehaviorTrait behavior)
    {
        switch (behavior)
        {
            case GuestBehaviorTrait.Parties:
                return "Loves to Party";

            case GuestBehaviorTrait.Smokes:
                return "Smoker";

            case GuestBehaviorTrait.HasPets:
                return "Pet Owner";

            default:
                return behavior.ToString();
        }
    }
}
