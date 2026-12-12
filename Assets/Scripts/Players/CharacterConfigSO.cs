using UnityEngine;
using SnackAndLadder.Core;

namespace SnackAndLadder.Players
{
    [CreateAssetMenu(fileName = "CharacterConfig", menuName = "Snack & Ladder/Character Config")]
    public sealed class CharacterConfigSO : ScriptableObject
    {
        public SnackCharacterId CharacterId;
        public string DisplayName = "Burger Buddy";
        public string Tagline = "Sizzling & Unstoppable!";
        public Color PrimaryColor = new Color(1f, 0.369f, 0.341f, 1f);
        public Color AccentColor = new Color(0.831f, 0.224f, 0.200f, 1f);
        public Sprite PortraitSprite;
        public Sprite TokenSprite;
    }
}
