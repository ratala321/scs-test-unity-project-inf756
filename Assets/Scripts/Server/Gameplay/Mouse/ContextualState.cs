using System;

namespace Assets.Scripts.Server.Gameplay.Mouse
{
    [Serializable]
    public class ContextualState
    {
        // true == win, false == lose
        public bool? fight;
    }
}
