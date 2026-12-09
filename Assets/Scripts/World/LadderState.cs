namespace Game.World
{
    public enum LadderState : int
    {
        Inactive = -1,
        GetOnTopFromRight = 0,
        GetOnTopFromLeft = 1,
        GetOnBottom = 2,
        GetOffTop = 3,
        GetOffBottom = 4,
        Climbing = 5,
        IdleRightFootDown = 6,
        IdleLeftFootDown = 7,
        SlidingDown = 8,
        KickDown = 9
    }
}
