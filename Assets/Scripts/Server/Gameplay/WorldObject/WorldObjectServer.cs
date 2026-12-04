using Newtonsoft.Json.Linq;
using System;

namespace Assets.Scripts.Server.Gameplay.WorldObject
{

    [Serializable]
    public class WorldObjectServer
    {
        public int id;
        public WorldObjectType type;
        public JToken state;
        public PositionServer position;
    }
}
