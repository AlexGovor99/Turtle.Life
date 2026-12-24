using UnityEngine;
using System.Collections.Generic;

namespace TurtleLife.Characters
{
    public interface IInteractable
    {
        // Return positive infinity for an unavailable target or a blocked approach.
        float DistanceFrom(Vector3 feet);
    }

    public static class TurtleInteractor
    {
        public static IInteractable Nearest(Vector3 feet, IReadOnlyList<IInteractable> targets)
        {
            float reach = 1.55f;
            IInteractable nearest = null;
            foreach (var target in targets)
            {
                float distance = target.DistanceFrom(feet);
                if (distance > reach) continue;
                reach = distance;
                nearest = target;
            }
            return nearest;
        }
    }

    // One instance per NetworkDemo. Only the host advances the effort and roll phases.
    public sealed class CooperativeRock : MonoBehaviour, IInteractable
    {
        public const int Green = 1, Orange = 2;
        private const float StartZ = -2.3f;
        private const float PushDistance = .65f;
        private const float RollDistance = 6.35f;
        private Transform visual;
        private Mesh mesh;
        private IInteractable[] targets;
        public float Progress { get; private set; }
        public int Helpers { get; private set; }
        public bool Released => Progress >= 1;
        public bool Finished => Progress >= 2;

        public float DistanceFrom(Vector3 feet)
        {
            float gap = transform.position.z - .8f - feet.z;
            if (!isActiveAndEnabled || Released || Mathf.Abs(feet.x) > 1.75f ||
                Mathf.Abs(feet.y) > .5f || gap < 0) return float.PositiveInfinity;
            // Maintain contact throughout the short shove from the same starting stance.
            return Mathf.Max(0, gap - Progress * PushDistance);
        }

        public bool InReach(Vector3 feet) => ReferenceEquals(TurtleInteractor.Nearest(feet, targets), this);

        public void Step(Vector3 green, bool greenHeld, Vector3 orange, bool orangeHeld, float seconds)
        {
            if (Finished) return;
            int helpers = 0;
            if (greenHeld && InReach(green)) helpers |= Green;
            if (orangeHeld && InReach(orange)) helpers |= Orange;
            float next = Progress;
            if (Released) next = Mathf.Min(2, next + seconds / 1.8f);
            else if (helpers == (Green | Orange)) next = Mathf.Min(1, next + seconds / 2f);
            Apply(next, helpers);
        }

        public void Apply(float progress, int helpers)
        {
            Progress = Mathf.Clamp(progress, 0, 2);
            Helpers = Released ? 0 : helpers & (Green | Orange);
            float roll = Mathf.Max(0, Progress - 1);
            float travel = PushDistance * Mathf.Min(Progress, 1) + RollDistance * roll * roll;
            float z = StartZ + travel;
            float ground = Mathf.Clamp(-(z + 1f) * Mathf.Tan(20f * Mathf.Deg2Rad), -2f, 0f);
            transform.position = new Vector3(0, ground + .8f, z);
            visual.localRotation = Quaternion.Euler(travel / .8f * Mathf.Rad2Deg, 0, 0);
        }

        public static CooperativeRock Create(Transform parent, Material material)
        {
            // Fixed banks close the bypasses. The physics shape never spins into a player.
            for (int side = -1; side <= 1; side += 2)
            {
                var bank = GameObject.CreatePrimitive(PrimitiveType.Cube);
                bank.name = "Ramp bank";
                bank.transform.SetParent(parent, false);
                bank.transform.position = new Vector3(side * 4.35f, .8f, StartZ);
                bank.transform.localScale = new Vector3(4.9f, 1.6f, 1.25f);
                Paint(bank.GetComponent<Renderer>(), material, new Color(.32f,.44f,.42f));
            }

            var root = new GameObject("Heavy rock");
            root.transform.SetParent(parent, false);
            root.AddComponent<BoxCollider>().size = new Vector3(3.65f, 1.6f, 1.6f);
            var rock = root.AddComponent<CooperativeRock>();
            rock.targets = new IInteractable[] { rock };
            rock.visual = new GameObject("Faceted stone").transform;
            rock.visual.SetParent(root.transform, false);
            rock.mesh = MakeStone();
            rock.visual.gameObject.AddComponent<MeshFilter>().sharedMesh = rock.mesh;
            Paint(rock.visual.gameObject.AddComponent<MeshRenderer>(), material, new Color(.72f,.42f,.22f));
            rock.Apply(0, 0);
            return rock;
        }

        private static void Paint(Renderer renderer, Material material, Color tint)
        {
            renderer.sharedMaterial = material;
            var properties = new MaterialPropertyBlock();
            properties.SetColor("_BaseColor", tint);
            renderer.SetPropertyBlock(properties);
        }

        private static Mesh MakeStone()
        {
            var vertices = new List<Vector3>();
            var indices = new List<int>();
            float[] x = { -1.82f, -1.8f, -1.36f, -.3f, 1.28f, 1.8f, 1.82f };
            float[] radius = { 0, .51f, .82f, .89f, .83f, .55f, 0 };
            Vector3 Point(int ring, int side)
            {
                float angle = side * Mathf.PI / 5 + ring * .08f;
                return new Vector3(x[ring], Mathf.Cos(angle) * radius[ring], Mathf.Sin(angle) * radius[ring]);
            }
            void Face(Vector3 a, Vector3 b, Vector3 c)
            {
                int first = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c);
                indices.Add(first); indices.Add(first+1); indices.Add(first+2);
            }
            for (int i = 0; i < x.Length - 1; i++)
            for (int j = 0; j < 10; j++)
            {
                if (i > 0) Face(Point(i,j), Point(i,j+1), Point(i+1,j));
                if (i < x.Length - 2) Face(Point(i+1,j), Point(i,j+1), Point(i+1,j+1));
            }
            var result = new Mesh { name = "Ramp boulder" };
            result.SetVertices(vertices);
            result.SetTriangles(indices, 0);
            result.RecalculateNormals();
            return result;
        }

        private void OnDestroy()
        {
            if (mesh != null) Destroy(mesh);
        }
    }
}
