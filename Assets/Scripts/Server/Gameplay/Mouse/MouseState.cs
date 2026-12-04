using System;

namespace Assets.Scripts.Server.Gameplay.Mouse
{
    [Serializable]
    public struct MouseState
    {
        public int hunger;
        public int sanity;
        public bool alive;
    }
}
