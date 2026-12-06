using Newtonsoft.Json.Linq;
using System;

namespace Assets.Scripts.Server.Gameplay.WorldObject
{
    public class ContextualState
    {
        public bool fight;
    }

    [Serializable]
    public class WorldObjectServer
    {
        public int id;
        public WorldObjectType type;
        public ContextualState state;
        public PositionServer position;
    }
}
