using FishNet.Broadcast;

namespace Graves;

public struct GraveMsg : IBroadcast
{
	public const byte TakeAll = 1;

	public const byte SetNote = 2;

	public const byte SetListed = 3;

	public const byte Reply = 10;

	public byte Kind;

	public uint Ship;

	public ushort Part;

	public string Text;

	public bool Flag;
}
