using System;

namespace Assets.Scripts.Server.Gameplay.Mouse
{
    [Serializable]
    public class MouseServer
    {
        public int id;
        public MouseState state;
        public PositionServer position;

        // Optional: omitted or null when not in a fight
        public ContextualState contextualState;

        public AiAlgorithm aiAlgorithm;
    }
}
