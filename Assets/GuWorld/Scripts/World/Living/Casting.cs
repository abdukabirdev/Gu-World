using GuWorld.Actors;
using GuWorld.Core.Living;
using UnityEngine;

namespace GuWorld.World
{
    /// <summary>All that one can throw or call up on the empty map.</summary>
    public enum Spell { Blade, Blow, Blast, Boulder, Fireball, Flames, Meteor, Lava, WaterBall, Jet, Wave, Frost, Icicle, Spikes, Hail, Bolt, Arc, Gust, Whirl, Fog, Quake }

    /// <summary>What a look, or a thing on its way, meets first.</summary>
    public struct Met
    {
        public bool Any, Wet, Trunk, Limb, Bush, Stone, Log;
        /// <summary>How far that is, how high the bush is that was met.</summary>
        public float Far, Tall;
        public Vector3 At, Out;
    }

    /// <summary>
    /// The one way in for everything that is thrown by hand or called up: what there is, how strong it is, where it goes.
    /// It may be sent anywhere, into the air too. What flies lives in <see cref="Flights"/>, what stays a while and works by
    /// itself in <see cref="Phenomena"/>; what acts at once is a plain force (<see cref="LivingField.Strike"/>) with its picture (<see cref="Shots"/>).
    /// </summary>
    public static class Casting
    {
        public sealed class Kind
        {
            public readonly Spell Spell;
            /// <summary>Its name, its family, what it does, in words for the one who plays.</summary>
            public readonly string Name, Family, Does;
            public readonly ImpactKind Force;
            public float Power { get; private set; }
            public float Radius { get; private set; }
            public readonly Color Colour;

            public Kind(Spell spell, string name, string family, ImpactKind force, float power, float radius, int colour, string does)
            {
                Spell = spell;
                Name = name;
                Family = family;
                Force = force;
                Power = power;
                Radius = radius;
                Colour = Models.Rgb(colour);
                Does = does;
            }

            /// <summary>The same, so many times as strong and as wide.</summary>
            public Kind Times(float power, float size)
            {
                if (Mathf.Approximately(power, 1) && Mathf.Approximately(size, 1))
                {
                    return this;
                }

                var other = (Kind)MemberwiseClone();
                other.Power *= power;
                other.Radius *= size;

                return other;
            }
        }

        public static readonly Kind[] All =
        {
            new Kind(Spell.Blade, "Разрез", "Сила", ImpactKind.Cut, 14, 1.2f, 0xCFE6FF, "Летит по прямой и режет всё, пока хватает силы. Правая кнопка наклоняет лезвие"),
            new Kind(Spell.Blow, "Удар", "Сила", ImpactKind.Blow, 40, 1.2f, 0xE8DCC8, "Ломает стволы, колет камни, вминает землю"),
            new Kind(Spell.Blast, "Взрыв", "Сила", ImpactKind.Blast, 18, 3, 0xFFC27A, "Воронка, столб земли, всё лёгкое разлетается"),
            new Kind(Spell.Boulder, "Валун", "Сила", ImpactKind.Weight, 30, 0.9f, 0xA9A59B, "Камень в полтонны: катится, валит деревья, тонет"),
            new Kind(Spell.Fireball, "Огненный шар", "Огонь", ImpactKind.Fire, 9, 2.4f, 0xFF8A3C, "Летит и лопается огнём на том, что встретит, или в воздухе"),
            new Kind(Spell.Flames, "Струя огня", "Огонь", ImpactKind.Fire, 6, 1.7f, 0xFF6A2B, "Бьёт на два десятка шагов"),
            new Kind(Spell.Meteor, "Метеор", "Огонь", ImpactKind.Blast, 80, 6.5f, 0xFF4E1F, "Горящая глыба с неба"),
            new Kind(Spell.Lava, "Лава", "Огонь", ImpactKind.Fire, 10, 1.2f, 0xFF3A0E, "Течёт вниз, жжёт, от воды и холода каменеет"),
            new Kind(Spell.WaterBall, "Водяной шар", "Вода", ImpactKind.Water, 16, 3.2f, 0x6FC3E8, "Два ведра воды одним комом: тушит и смывает"),
            new Kind(Spell.Jet, "Струя воды", "Вода", ImpactKind.Water, 8, 2.6f, 0x4FA9D8, "Летит дугой и бьёт, куда упадёт"),
            new Kind(Spell.Wave, "Волна", "Вода", ImpactKind.Water, 10, 3, 0x2F86B8, "Вал в рост человека бежит вперёд"),
            new Kind(Spell.Frost, "Мороз", "Лёд", ImpactKind.Cold, 12, 4, 0xBFEFFF, "Студит землю и воду вокруг"),
            new Kind(Spell.Icicle, "Ледяное копьё", "Лёд", ImpactKind.Cold, 30, 3.4f, 0x8FDBFF, "Пробивает и промораживает: воду — на метр вглубь"),
            new Kind(Spell.Spikes, "Ледяные шипы", "Лёд", ImpactKind.Cold, 8, 1.4f, 0xA8E6FF, "Лезут из земли грядой"),
            new Kind(Spell.Hail, "Град", "Лёд", ImpactKind.Blow, 1.2f, 9, 0xDDF2FA, "Десять секунд льда с неба"),
            new Kind(Spell.Bolt, "Молния с неба", "Молния", ImpactKind.Lightning, 8, 2.4f, 0xCFC4FF, "Бьёт сверху, в дерево — с макушки"),
            new Kind(Spell.Arc, "Молния из руки", "Молния", ImpactKind.Lightning, 6, 1.6f, 0xB6A6FF, "Бьёт туда, куда смотришь"),
            new Kind(Spell.Gust, "Ветер", "Воздух", ImpactKind.Wind, 14, 9, 0xD9F0E4, "Гонит огонь, туман, листву и лёгкое"),
            new Kind(Spell.Whirl, "Смерч", "Воздух", ImpactKind.Wind, 16, 5, 0xB9C9C0, "Идёт сам, поднимает листья, воду и огонь"),
            new Kind(Spell.Fog, "Ядовитый туман", "Воздух", ImpactKind.Cold, 1, 7, 0x9CCB4E, "Стелется по ветру, губит зелень; от огня вспыхивает"),
            new Kind(Spell.Quake, "Землетрясение", "Земля", ImpactKind.Blow, 10, 26, 0xC59A6A, "Трещины, обвалы, деревья кренятся"),
        };

        public static Kind Of(Spell spell)
        {
            foreach (var one in All)
            {
                if (one.Spell == spell)
                {
                    return one;
                }
            }

            return All[0];
        }

        /// <summary>The plain one of each force.</summary>
        public static Spell Plain(ImpactKind force) => force switch
        {
            ImpactKind.Cut => Spell.Blade, ImpactKind.Blow => Spell.Blow, ImpactKind.Blast => Spell.Blast, ImpactKind.Fire => Spell.Flames, ImpactKind.Water => Spell.Jet,
            ImpactKind.Cold => Spell.Frost, ImpactKind.Lightning => Spell.Bolt, ImpactKind.Wind => Spell.Gust, _ => Spell.Boulder,
        };

        // ------------------------------------------------------------------ What is in the way

        static readonly RaycastHit[] hits = new RaycastHit[24];

        /// <param name="wide">How far aside of the way a trunk is met.</param>
        /// <param name="leaves">Whether a thin bough or a bush stops it.</param>
        /// <param name="wood">Whether trunks and logs stop it; a blade goes through them.</param>
        public static Met Meet(Vector3 from, Vector3 way, float far, float wide = 0, bool leaves = true, bool wood = true)
        {
            var met = new Met { Far = far, Out = -way };
            var n = Physics.RaycastNonAlloc(from, way, hits, far, ~0, QueryTriggerInteraction.Ignore);

            for (var i = 0; i < n; i++)
            {
                var hit = hits[i];

                if (hit.distance >= met.Far && met.Any || hit.collider is CharacterController)
                {
                    continue;
                }

                var trunk = hit.collider.GetComponent<TreeSolid>() != null;
                var log = !trunk && hit.collider.GetComponentInParent<LogBody>() != null;

                if (!wood && (trunk || log))
                {
                    continue;
                }

                met.Any = true;
                met.Far = hit.distance;
                met.Out = hit.normal;
                met.Trunk = trunk;
                met.Log = log;
                met.Stone = !trunk && !log && (hit.collider.name.StartsWith("boulder") || hit.collider.name.StartsWith("Stone") || hit.collider.name.StartsWith("Loose"));
            }

            met.At = from + way * met.Far;
            var near = met.Far;

            // Water has no solid: what is thrown into a river strikes its face, not its bed. Under water there is no face to meet.
            if (!Under(from) && LivingField.WaterOn(from, way, ref near) && near <= met.Far)
            {
                met = new Met { Any = true, Wet = true, Far = near, At = from + way * near, Out = Vector3.up };
            }

            near = met.Far;

            if (leaves && Forest.ShrubOn(from, way, ref near, out var shrub))
            {
                met = new Met { Any = true, Bush = true, Far = near, At = from + way * near, Out = -way, Tall = shrub.Height };
            }

            near = met.Far;

            if (leaves && LivingField.LimbOn(from, way, ref near, out var on) && near <= met.Far)
            {
                met = new Met { Any = true, Limb = true, Far = near, At = on, Out = -way };
            }

            near = met.Far;

            if (wood && wide > 0 && LivingField.TrunkOn(from, way, wide, ref near, out on) && near <= met.Far)
            {
                met = new Met { Any = true, Trunk = true, Far = near, At = on, Out = -way };
            }

            return met;
        }

        /// <summary>Whether a place lies under the water's face.</summary>
        public static bool Under(Vector3 at) => LivingField.Instance != null && LivingField.Instance.Rules != null && LivingField.Instance.Rules.Water(at.x, at.z) is float face && at.y < face && at.y > Ground.HeightAt(at.x, at.z) - 1;

        /// <summary>The height of the ground, or of the water over it.</summary>
        static float Top(Vector3 at) => Mathf.Max(Ground.SampleHeight(at), LivingField.Top(at.x, at.z));

        /// <summary>How high one hovers over the land, metres; on one's feet, nothing.</summary>
        public static float Aloft(Vector3 eye) => Mathf.Max(0, eye.y - Top(eye) - 3);

        /// <summary>The ground, or the water over it, under what one looks at; with nothing before the eyes, so many metres ahead.</summary>
        public static Vector3 Foot(Vector3 eye, Vector3 way, float far, float else_)
        {
            // From the air one points farther: what is called up comes where one looks, not under one's feet.
            var aloft = Aloft(eye);
            far = Mathf.Max(far, Mathf.Min(far + aloft * 6, 320));
            var met = Meet(eye + way * 0.4f, way, far, 0, false, false);
            var at = met.Any ? met.At : Over(eye, way, far) ?? eye + way * Mathf.Max(else_, Mathf.Min(aloft * 2.6f, 240));
            at.y = Top(at);

            return at;
        }

        /// <summary>Where a look comes down on the land, by its heights alone: so far off there is nothing it could run against.</summary>
        static Vector3? Over(Vector3 eye, Vector3 way, float far)
        {
            const float Step = 4;

            // Under the ground or under water one is below the land from the start.
            if (eye.y < Top(eye))
            {
                return null;
            }

            for (var gone = Step; gone < far; gone += Step)
            {
                var at = eye + way * gone;

                if (at.y > Top(at))
                {
                    continue;
                }

                float above = gone - Step, below = gone;

                for (var i = 0; i < 6; i++)
                {
                    var half = (above + below) / 2;
                    at = eye + way * half;
                    (above, below) = at.y > Top(at) ? (half, below) : (above, half);
                }

                return eye + way * below;
            }

            return null;
        }

        // ------------------------------------------------------------------ Thrown

        /// <summary>Throws one, or calls it up. False: it could do nothing there.</summary>
        /// <param name="roll">How far a blade is turned about its way, degrees: 0 lies flat, 90 stands on its edge.</param>
        public static bool Cast(Kind with, Vector3 eye, Vector3 way, Side from = Side.Level, float roll = 0)
        {
            way = way.normalized;
            var level = Vector3.ProjectOnPlane(way, Vector3.up);
            level = level.sqrMagnitude > 0.001f ? level.normalized : Vector3.forward;

            if (Hollows.In(eye))
            {
                switch (with.Spell)
                {
                    case Spell.Bolt:
                        // No sky over one's head: from the hand, then.
                        with = Of(Spell.Arc);
                        break;
                    case Spell.Quake:
                        Hollows.Rumble(eye, with.Power);

                        return true;
                    case Spell.Meteor:
                    case Spell.Hail:
                    case Spell.Whirl:
                    case Spell.Fog:
                    case Spell.Lava:
                    case Spell.Wave:
                    case Spell.Spikes:
                        Game.Say("«" + with.Name + "» в пещере не вызвать: нужно открытое место");

                        return false;
                }

                from = Side.Level;
            }

            switch (with.Spell)
            {
                case Spell.Blade when from == Side.Level:
                    Flights.Blade(eye, way, with.Power, with.Radius, roll);

                    return true;
                case Spell.Fireball:
                    Flights.Fireball(eye, way, with.Power, with.Radius);

                    return true;
                case Spell.WaterBall:
                    Flights.WaterBall(eye, way, with.Power, with.Radius);

                    return true;
                case Spell.Icicle:
                    Flights.Icicle(eye, way, with.Power, with.Radius);

                    return true;
                case Spell.Boulder:
                    Flights.Boulder(eye, way, with.Radius);

                    return true;
                case Spell.Meteor:
                    Flights.Meteor(Foot(eye, way, 300, 70), level, with.Power, with.Radius);

                    return true;
                case Spell.Gust when from == Side.Level:
                    Flights.Gale(eye, way, with.Power, with.Radius);

                    return true;
                case Spell.Lava:
                case Spell.Wave:
                case Spell.Spikes:
                case Spell.Hail:
                case Spell.Whirl:
                case Spell.Fog:
                case Spell.Quake:
                    Phenomena.Call(with, eye, way, level);

                    return true;
                default:
                    return Strike(with, eye, way, level, from);
            }
        }

        /// <summary>How far a plain force reaches from the hand; what has met nothing by then ends in the air.</summary>
        static float Range(Spell spell) => spell switch { Spell.Flames => 22, Spell.Frost => 26, Spell.Blow => 30, Spell.Jet => 60, Spell.Arc => 60, _ => 70 };

        /// <summary>A plain force: it acts where one looks, as soon as its picture is there.</summary>
        static bool Strike(Kind with, Vector3 eye, Vector3 way, Vector3 level, Side from)
        {
            var range = Range(with.Spell);
            // From the air it reaches down to what one points at; a stream of fire or cold is spent sooner.
            range += Mathf.Min(Aloft(eye) * (range < 30 ? 1.6f : 4), range < 30 ? 70 : 250);
            // A blade is wide, so is a gust: it meets the trunk it passes, not only what one looks at.
            var wide = from != Side.Level ? 0 : with.Force == ImpactKind.Cut ? 0.9f : with.Force == ImpactKind.Wind ? 1.5f : with.Force == ImpactKind.Blow ? 0.45f : 0;
            var met = Meet(eye + way * 0.4f, way, range, wide);

            if (!met.Any && Over(eye, way, range) is Vector3 land)
            {
                (met.Any, met.At, met.Far, met.Out) = (true, land, (land - eye).magnitude, Vector3.up);
                met.Wet = LivingField.Top(land.x, land.z) > Ground.SampleHeight(land);
            }

            // The great fall hangs before its wall, and answers for itself.
            if (Cataracts.Instance != null && Cataracts.Instance.Meets(eye, way, met.Any ? met.Far + 0.4f : range, out var curtain))
            {
                var into = new Impact(with.Force, with.Power, LivingField.To(curtain), LivingField.To(way), with.Radius);
                Shots.Send(into, eye, way, () => Cataracts.Instance?.Struck(into, curtain));

                return true;
            }

            var along = with.Force == ImpactKind.Cut || with.Force == ImpactKind.Blow || with.Force == ImpactKind.Wind;
            var at = met.At;

            if (!met.Any)
            {
                if (with.Spell == Spell.Jet)
                {
                    return Falls(with, eye, way);
                }

                if (with.Spell == Spell.Bolt)
                {
                    // From the sky it always comes down to something.
                    at = Foot(eye, way, 70, 55);
                }
                else
                {
                    at = eye + way * (with.Spell == Spell.Flames ? 15 : with.Spell == Spell.Frost ? 12 : with.Spell == Spell.Blow ? 5 : with.Spell == Spell.Arc ? 34 : 45);
                }
            }

            var under = Ground.SampleHeight(at);
            var goes = along ? way : Vector3.down;

            if (with.Force == ImpactKind.Water)
            {
                // A jet comes as it was thrown, and runs on that way.
                goes = (level + Vector3.down * Mathf.Clamp(-way.y / Mathf.Max(0.3f, new Vector2(way.x, way.z).magnitude), 0.35f, 3)).normalized;
            }

            if (with.Force == ImpactKind.Blast && from == Side.Level && at.y > under + 0.6f)
            {
                // It goes off at a trunk's side, not over it.
                goes = level;
            }

            if (Hollows.In(at))
            {
                // Walls and a roof are struck as the floor is.
                goes = way;
            }

            if (met.Bush && !along)
            {
                // Fire, water, cold, a blast take the bush from its foot.
                at.y = Mathf.Min(at.y, under + met.Tall * 0.3f);
            }

            switch (from)
            {
                case Side.Above:
                    goes = (Vector3.down + level * 0.12f).normalized;
                    break;
                case Side.Below:
                    goes = (Vector3.up + level * 0.25f).normalized;
                    // It comes out of the ground under what one looks at.
                    at.y = at.y < under + 4 ? under + 0.05f : at.y;
                    break;
            }

            if (with.Spell == Spell.Arc)
            {
                goes = way;
                Lightning.Strike(Shots.Hand(eye, way), at);
            }
            else if (with.Force == ImpactKind.Lightning)
            {
                if (from != Side.Below && LivingField.TreeAt(at, out var tree))
                {
                    // Of a tree it strikes the very top, and runs down the trunk.
                    var aside = Vector3.ProjectOnPlane(eye - tree.At, Vector3.up).normalized * (tree.Radius + 0.05f);
                    at = tree.At + tree.Turn * Vector3.up * tree.Height * 0.97f;
                    Lightning.Strike(at + Vector3.up * 110 + way * 12, at, tree.At + aside);
                }
                else
                {
                    Lightning.Strike(at + Vector3.up * 110 + way * 12, at);
                }

                Atmosphere.Lighten();
            }

            var blow = new Impact(with.Force, with.Power, LivingField.To(at), LivingField.To(goes), with.Radius) { Round = from == Side.Round };

            if (with.Force == ImpactKind.Cut && from != Side.Level && from != Side.Round)
            {
                // A chop: the edge lies along the look, so the halves fall to the right and the left.
                blow.Edge = LivingField.To(level);
            }

            var low = at.y < under + 0.6f || !along || met.Wet;
            var shake = with.Force == ImpactKind.Blast ? 0.4f : 0.1f;
            // One sees what one strikes with; it does its work when it is there.
            Shots.Send(blow, eye, way, () =>
            {
                LivingField.Strike(blow, low);
                Game.Shake(shake);
            });

            return true;
        }

        /// <summary>A jet thrown up at nothing: it comes down where it will.</summary>
        static bool Falls(Kind with, Vector3 eye, Vector3 way)
        {
            const float fast = 19;
            var hand = Shots.Hand(eye, way);
            var at = hand;
            var speed = way * fast;
            var flight = 0f;

            for (; flight < 6; flight += 0.04f)
            {
                var step = speed * 0.04f + Vector3.down * (9.8f * 0.0008f);
                var met = Meet(at, step.normalized, step.magnitude, 0, false);

                if (met.Any)
                {
                    at = met.At;
                    break;
                }

                at += step;
                speed += Vector3.down * 9.8f * 0.04f;
            }

            var level = Vector3.ProjectOnPlane(speed, Vector3.up);
            var blow = new Impact(with.Force, with.Power, LivingField.To(at), LivingField.To((level.normalized + Vector3.down * 0.8f).normalized), with.Radius);
            Shots.Spout(hand, at, with.Radius, Mathf.Max(0.2f, flight), () => LivingField.Strike(blow));

            return true;
        }
    }
}
