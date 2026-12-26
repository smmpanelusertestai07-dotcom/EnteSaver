// The lobby's hero answers the player's thumb (not in Godot): a tap on him turns his head to the thumb and has him make one of
// his small acts (CharacterModel.AnswerThumb). LobbyEntry sees the tap (LobbyTap) and says where it was.
using UnityEngine;
using WolfArena.Game;

namespace WolfArena.App
{
    public sealed partial class LobbyStage
    {
        /// <summary>What of the screen is him: so far to each side of his middle and so high above his feet (m), with a little
        /// room for a thumb.</summary>
        public const float HERO_HALF_W = 0.42f, HERO_H = 1.86f, HERO_ROOM = 0.06f;

        /// <summary>The thumb is held up so far before him, toward the camera (m): there he looks.</summary>
        public const float THUMB_BEFORE = 0.7f;

        /// <summary>Whether the hero is at `screen` (pixels, y up). Allocates nothing.</summary>
        public bool OnHero(Vector2 screen) => On(heroHolder, screen);

        bool On(Transform man, Vector2 screen)
        {
            if (Camera == null || man == null)
                return false;
            Vector3 feet = man.position, at = Camera.WorldToScreenPoint(feet), top = Camera.WorldToScreenPoint(feet + Vector3.up * HERO_H);
            if (at.z <= 0f)
                return false;
            float metre = (top.y - at.y) / HERO_H, room = HERO_ROOM * metre;
            return Mathf.Abs(screen.x - at.x) <= HERO_HALF_W * metre && screen.y >= at.y - room && screen.y <= top.y + room;
        }

        /// <summary>A tap at `screen`: the hero under it answers. Returns whether it was on him.</summary>
        public bool TouchHero(Vector2 screen)
        {
            if (!OnHero(screen))
                return false;
            (Hero as CharacterModel)?.AnswerThumb(Before(heroHolder, screen));
            return true;
        }

        /// <summary>A tap at `screen`: the friend of the row under it answers, he alone. Returns whether it was on one.</summary>
        public bool TouchMember(Vector2 screen)
        {
            foreach (var kv in members)
            {
                Member m = kv.Value;
                if (!On(m.Holder, screen))
                    continue;
                (m.Model as CharacterModel)?.AnswerThumb(Before(m.Holder, screen));
                return true;
            }
            return false;
        }

        // the thumb at `screen`, held up before him
        Vector3 Before(Transform man, Vector2 screen)
        {
            Ray thumb = Camera.ScreenPointToRay(screen);
            Vector3 toEye = Camera.transform.position - man.position;
            toEye.y = 0f;
            toEye.Normalize();
            float along = Vector3.Dot(thumb.direction, toEye);
            return Mathf.Abs(along) < 1e-4f ? Camera.transform.position
                : thumb.GetPoint((THUMB_BEFORE - Vector3.Dot(thumb.origin - man.position, toEye)) / along);
        }
    }
}
