using System;
using System.Collections;
using UnityEngine;
using WarehouseTycoon.Core;

namespace WarehouseTycoon.Warehouse
{
    /// <summary>Arrives at / departs from a dock with a simple eased path animation.</summary>
    public class TruckActor : MonoBehaviour
    {
        public Transform Body;          // visual pivot (model nose = local +Z after model yaw)
        public float Speed = 7f;
        public bool AtDock { get; private set; }
        /// <summary>When true the body keeps its initial yaw (straight reverse-into-dock moves).</summary>
        public bool LockYaw;

        Coroutine _driveRoutine;

        public void Bind(Transform body) => Body = body;

        public void DriveTo(Vector3[] path, Action onDone)
        {
            if (_driveRoutine != null) StopCoroutine(_driveRoutine);
            _driveRoutine = StartCoroutine(DriveRoutine(path, onDone));
        }

        IEnumerator DriveRoutine(Vector3[] path, Action onDone)
        {
            for (int i = 0; i < path.Length; i++)
            {
                var target = path[i];
                target.y = transform.position.y;
                while (true)
                {
                    float dt = GameManager.SimDeltaTime;
                    if (dt <= 0f) { yield return null; continue; }

                    Vector3 to = target - transform.position;
                    to.y = 0f;
                    float d = to.magnitude;
                    if (d < 0.2f) break;

                    float speed = Speed * (i == path.Length - 1 ? Mathf.Lerp(0.35f, 1f, Mathf.Clamp01(d / 6f)) : 1f);
                    Vector3 step = to.normalized * (speed * dt);
                    if (step.magnitude > d) step = to;
                    transform.position += step;

                    if (to.sqrMagnitude > 0.01f && !LockYaw && Body != null)
                    {
                        var look = Quaternion.LookRotation(to.normalized, Vector3.up);
                        Body.rotation = Quaternion.RotateTowards(Body.rotation, look, 140f * dt);
                    }
                    yield return null;
                }
            }
            _driveRoutine = null;
            onDone?.Invoke();
        }

        public void SetDocked(bool docked) => AtDock = docked;
    }

    /// <summary>Rolling belt with looping cartons (Receiving → QC outfeed).</summary>
    public class ConveyorActor : MonoBehaviour
    {
        public float Length = 6f;
        public float Speed = 1.1f;
        public int CartonCount = 3;

        Transform[] _cartons;
        Material _beltMat;

        public void Build(float length, Color[] cartonColors)
        {
            Length = length;
            _beltMat = new Material(WorldMaterials.Textured(Color.white, WorldMaterials.Belt(), 4f, 0.45f));

            // frame + belt surface
            Prim.Box(transform, "frame", new Vector3(0, 0.45f, 0), new Vector3(length, 0.18f, 1.2f),
                WorldMaterials.Get(new Color(0.35f, 0.38f, 0.42f), 0.5f, 0.6f));
            Prim.Box(transform, "belt", new Vector3(0, 0.56f, 0), new Vector3(length, 0.05f, 1.05f), _beltMat);
            for (int i = -1; i <= 1; i += 2)
                for (float x = -length / 2f + 0.5f; x < length / 2f; x += 1.6f)
                    Prim.Cylinder(transform, "leg", new Vector3(x, 0.2f, i * 0.5f), new Vector3(0.09f, 0.4f, 0.09f),
                        WorldMaterials.Get(new Color(0.3f, 0.32f, 0.36f), 0.4f, 0.7f));

            _cartons = new Transform[CartonCount];
            for (int i = 0; i < CartonCount; i++)
            {
                var c = new GameObject("carton").transform;
                c.SetParent(transform, false);
                Color col = cartonColors != null && cartonColors.Length > 0
                    ? cartonColors[i % cartonColors.Length]
                    : new Color(0.72f, 0.58f, 0.38f);
                Prim.Box(c, "body", new Vector3(0, 0.9f, 0), new Vector3(0.7f, 0.55f, 0.7f), WorldMaterials.Get(col, 0.15f));
                _cartons[i] = c;
            }
        }

        void OnDestroy()
        {
            if (_beltMat != null) Destroy(_beltMat);
        }

        void Update()
        {
            if (_cartons == null) return;
            float dt = GameManager.SimDeltaTime;
            if (dt <= 0f) return;
            float half = Length / 2f - 0.4f;
            for (int i = 0; i < _cartons.Length; i++)
            {
                var t = _cartons[i];
                if (t == null) continue;
                float span = half * 2f;
                float x = t.localPosition.x + Speed * dt;
                if (x > half) x -= span;
                t.localPosition = new Vector3(x, 0f, 0f);
            }
            if (_beltMat != null && _beltMat.mainTexture != null && _beltMat.HasProperty("_BaseMap"))
            {
                var off = _beltMat.GetTextureOffset("_BaseMap");
                off.x += Speed * dt * 0.5f;
                _beltMat.SetTextureOffset("_BaseMap", off);
            }
        }
    }

    /// <summary>Warehouse worker wandering between corridors for ambient life.</summary>
    public class WorkerActor : MonoBehaviour
    {
        public float WalkSpeed = 1.6f;
        Vector3[] _waypoints;
        int _idx;
        float _wait;
        Transform _body;

        public void Build(Vector3[] waypoints, Color uniform, Color skin)
        {
            _waypoints = waypoints;
            _idx = UnityEngine.Random.Range(0, waypoints.Length);

            var root = new GameObject("worker-visual").transform;
            root.SetParent(transform, false);
            _body = root;
            var uni = WorldMaterials.Get(uniform, 0.3f);
            var sk = WorldMaterials.Get(skin, 0.45f);
            var helm = WorldMaterials.Get(new Color(0.95f, 0.75f, 0.15f), 0.4f);

            Prim.Cylinder(root, "torso", new Vector3(0, 0.75f, 0), new Vector3(0.42f, 0.45f, 0.42f), uni);
            Prim.Sphere(root, "head", new Vector3(0, 1.42f, 0), new Vector3(0.3f, 0.3f, 0.3f), sk);
            Prim.Cylinder(root, "helmet", new Vector3(0, 1.56f, 0), new Vector3(0.34f, 0.09f, 0.34f), helm);
            Prim.Cylinder(root, "legL", new Vector3(-0.11f, 0.22f, 0), new Vector3(0.14f, 0.44f, 0.14f),
                WorldMaterials.Get(new Color(0.16f, 0.2f, 0.28f), 0.3f));
            Prim.Cylinder(root, "legR", new Vector3(0.11f, 0.22f, 0), new Vector3(0.14f, 0.44f, 0.14f),
                WorldMaterials.Get(new Color(0.16f, 0.2f, 0.28f), 0.3f));
            Prim.Box(root, "vest", new Vector3(0, 0.95f, 0), new Vector3(0.46f, 0.36f, 0.46f),
                WorldMaterials.Get(new Color(0.95f, 0.55f, 0.1f), 0.35f));
        }

        float _walkPhase;

        void Update()
        {
            if (_waypoints == null || _waypoints.Length == 0 || _body == null) return;
            float dt = GameManager.SimDeltaTime;
            if (dt <= 0f) return;
            if (_wait > 0f) { _wait -= dt; return; }

            var target = _waypoints[_idx];
            target.y = transform.position.y;
            Vector3 to = target - transform.position;
            to.y = 0f;
            if (to.magnitude < 0.3f)
            {
                _idx = (_idx + 1) % _waypoints.Length;
                _wait = UnityEngine.Random.Range(0.6f, 3f);
                return;
            }
            transform.position += to.normalized * (WalkSpeed * dt);
            var look = Quaternion.LookRotation(to.normalized, Vector3.up);
            _body.rotation = Quaternion.RotateTowards(_body.rotation, look, 360f * dt);
            _walkPhase += dt * 8f;
            _body.localPosition = new Vector3(0f, Mathf.Abs(Mathf.Sin(_walkPhase)) * 0.04f, 0f);
        }
    }
}
