namespace Oracles;

// Ordinary object pools; ITEM and SPECIALOBJECT allocations have separate owners.
internal enum NativeObjectPool
{
    None,
    Enemy,
    Part,
    Interaction
}
