using Assets.Scripts.Server.Gameplay.Mouse;
using Assets.Scripts.Server.Gameplay.WorldObject;
using System;

namespace Assets.Scripts.Server
{
    [Serializable]
    public struct ServerTickResponse
    {
        public int mapId;
        public MouseServer[] mice;
        public WorldObjectServer[] objects;
    }
}
