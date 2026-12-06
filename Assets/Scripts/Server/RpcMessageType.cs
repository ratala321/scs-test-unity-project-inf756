
namespace Assets.Scripts.Server
{
    public enum RpcMessageType : ushort
    {
        IdSync = 0,
        Ping = 1,
        StartSimulation = 2,
        SimulationResponse = 3,
    }
}
