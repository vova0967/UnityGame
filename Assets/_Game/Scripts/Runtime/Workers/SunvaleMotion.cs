using UnityEngine;
namespace CityBuilder
{
    // Attach to the visible child. Pathfinding, selection and cargo still belong to the unit root.
    public sealed class SunvaleMotion : MonoBehaviour
    {
        Transform actor, left, right, armL, armR;
        Vector3 last;
        float phase, move;
        bool worker, ranged;
        float attack,workUntil;
        public static void Act(GameObject root,bool distance)
        {
            if(!root)return;
            var a=root.GetComponentInChildren<SunvaleMotion>();
            if(!a)return;
            a.ranged=distance;
            a.attack=distance?.43f:.34f;
            SunvaleAudio.Play(distance?"flight":"clash",.09f);
        }
        public static void Work(GameObject root)
        {
            if(!root)return;
            var a=root.GetComponentInChildren<SunvaleMotion>();
            if(!a||a.workUntil>Time.time+.05f)return;
            if(a.workUntil<=Time.time)SunvaleAudio.Play("craft",.55f);
            a.workUntil=Time.time+.2f;
        }
        public static bool Attach(GameObject root, string key, bool civilian = false, bool shadows = true)
        {
            var prefab = Resources.Load<GameObject>("SunvaleActors/" + key);
            if (!prefab) return false;
            var instance = Instantiate(prefab, root.transform, false);
            var view = instance.transform;
            view.localPosition = Vector3.down;
            view.localRotation = Quaternion.Euler(0, 180, 0);
            view.localScale = civilian ? new Vector3(3.04f, 2, 3.04f) : Vector3.one * 2;
            if (!shadows)
                foreach (var r in instance.GetComponentsInChildren<Renderer>())
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            // Keep the original root but remove its primitive, including for bandit visibility toggles.
            if (root.TryGetComponent<MeshFilter>(out var filter)) filter.sharedMesh = null;
            if (root.TryGetComponent<Renderer>(out var original)) original.enabled = false;
            if (view.Find("Foot_L"))
            {
                var a = instance.AddComponent<SunvaleMotion>();
                a.actor = root.transform;
                a.worker = civilian;
                a.left = view.Find("Foot_L"); a.right = view.Find("Foot_R");
                a.armL = view.Find("Hand_L"); a.armR = view.Find("Hand_R");
                a.last = a.actor.position;
                a.phase = Mathf.Abs(root.GetHashCode() % 57) * .11f;
            }
            return true;
        }
        void LateUpdate()
        {
            if (!actor || Time.deltaTime <= 0) return;
            Vector3 step = actor.position - last;
            last = actor.position; step.y = 0;
            bool walking = step.sqrMagnitude > .0000001f;
            if (worker && walking) actor.rotation = Quaternion.LookRotation(step);
            move = Mathf.MoveTowards(move, walking ? 1f : 0f, 10f * Time.deltaTime);
            phase += Time.deltaTime * Mathf.Lerp(2.6f, 9.5f, move);
            float stride = Mathf.Sin(phase);
            left.localRotation = Quaternion.Euler(28 * stride * move, 0, 0);
            right.localRotation = Quaternion.Euler(-28 * stride * move, 0, 0);
            float l=-stride*(3+15*move), r=-l, yaw=0, roll=0;
            if(attack>0)
            {
                float t=1-attack/(ranged?.43f:.34f);
                float pulse=Mathf.Sin(Mathf.PI*Mathf.Pow(t,.62f));
                if(ranged)
                {
                    l+=67*pulse; r+=49*pulse;
                    roll=28*pulse; yaw=12*Mathf.Sin(2*Mathf.PI*t);
                }
                else
                {
                    l+=57*pulse; r+=16*pulse;
                    roll=-34*Mathf.Sin(2*Mathf.PI*t); yaw=20*pulse;
                }
                attack=Mathf.Max(0,attack-Time.deltaTime);
            }
            else if(worker&&Time.time<workUntil&&!walking)
            {
                r+=32+28*Mathf.Sin(phase*3.6f);l+=14;
            }
            armL.localRotation=Quaternion.Euler(l,yaw,roll);
            armR.localRotation=Quaternion.Euler(r,-yaw,-roll*.7f);
            transform.localPosition = Vector3.up * (-1f + .035f * Mathf.Abs(stride) * move);
        }
    }
}
