using System.Collections.Generic;

namespace DTOs
{
    public readonly struct PlayerStateDto
    {
        public int Gold { get; }
        public List<string> Inventory { get; }
    
        public int Revision { get; }

        public PlayerStateDto(int gold, List<string> inventory, int revision)
        {
            Gold = gold;
            Inventory = inventory;
            Revision = revision;
        }
    }
}
