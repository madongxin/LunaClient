using System.Collections.Generic;
using UnityEngine;

namespace Luna.Combat
{
    // Only the visual child moves. World position, targeting and damage belong to the server.
    [DisallowMultipleComponent, DefaultExecutionOrder(400)]
    public sealed class SpringMonsterPose : MonoBehaviour
    {
        public const uint Puglin = 1401, Imp = 1402;
        public static bool Handles(uint id) => id == Puglin || id == Imp || id == 1505 || id == 1520;

        public static MonsterVisualEntry Entry(uint id)
        {
            bool pug = id == Puglin;
            return new MonsterVisualEntry {
                TemplateId = id, DisplayName = pug ? "溪谷棍手" : id==1520 ? "禁锤" : "赤角锤魔",
                Prefab = Resources.Load<GameObject>("SpringMonsters/" + (pug ? "Puglin" : "Imp")),
                Scale = pug ? 1.46f : 1.12f, HpBarHeight = pug ? 1.94f : 2.46f,
                CastTrigger = "Attack", TintColor = pug ? new Color(.66f,.84f,.31f) : new Color(.92f,.36f,.21f)
            };
        }

        public Animator rig;
        public SkinnedMeshRenderer body;
        public SkinnedMeshRenderer weapon;
        public bool isPuglin;
        Transform shoulder;
        Mesh scratch;
        readonly List<Vector3> vertices = new List<Vector3>();
        static readonly int Attack = Animator.StringToHash("Attack");
        static readonly int Fall = Animator.StringToHash("Death");
        bool settled;
        Quaternion restingArm;
        float offset;
        public void ResetPose()
        {
            settled=false;
            offset=0f;
            rig.transform.localPosition=Vector3.zero;
            rig.Rebind();
            rig.Play("Base Layer.Idle",0,0f);
        }

        void OnDestroy()
        {
            if (!scratch) return;
            if (Application.isPlaying) Destroy(scratch); else DestroyImmediate(scratch);
        }

        Vector3 slope;
        float ground;
        Terrain tile;
        Vector3 tileMin,tileMax;
        bool OnTile(Vector3 v)=>tile && v.x>=tileMin.x && v.z>=tileMin.z && v.x<=tileMax.x && v.z<=tileMax.z;
        float Floor(Vector3 v) => OnTile(v) ? tile.SampleHeight(v)+tileMin.y :
            MonsterEntityView.SampleTerrainY(v.x,v.z,transform.position.y);
        void GroundPlane()
        {
            var p=transform.position;
            if(!OnTile(p)){
                tile=null;
                foreach(var candidate in Terrain.activeTerrains) {
                    if(!candidate.terrainData)continue;
                    tile=candidate;tileMin=tile.GetPosition();tileMax=tileMin+tile.terrainData.size;
                    if(OnTile(p))break;
                    tile=null;
                }
            }
            ground=Floor(p);
            float H(float x,float z)=>Floor(p+new Vector3(x,0,z));
            slope=new Vector3(H(.5f,0)-H(-.5f,0),0,H(0,.5f)-H(0,-.5f));
        }
        float Lowest(SkinnedMeshRenderer skin, out Vector3 contact)
        {
            if(!scratch) {scratch = new Mesh {name="SpringContact",hideFlags=HideFlags.HideAndDontSave};scratch.MarkDynamic();}
            skin.BakeMesh(scratch);
            scratch.GetVertices(vertices);
            var matrix=skin.transform.localToWorldMatrix;
            var center=transform.position;
            contact=skin.transform.position;
            float low=float.PositiveInfinity;
            int count=vertices.Count;
            for(int i=0;i<count;i++)
            {
                var world=matrix.MultiplyPoint3x4(vertices[i]);
                // Reject high vertices cheaply, then use the actual height at each contact.
                if(world.y-ground-Vector3.Dot(world-center,slope)>low+.12f)continue;
                float h=world.y-Floor(world);
                if(h>=low) continue;
                low=h;
                contact=world;
            }
            return low;
        }

        void LateUpdate() => Conform();

        public void Conform()
        {
            var state=rig.GetCurrentAnimatorStateInfo(0);
            bool blending=rig.IsInTransition(0);
            int next=blending ? rig.GetNextAnimatorStateInfo(0).shortNameHash : 0;
            bool dying=state.shortNameHash==Fall || next==Fall;
            if (dying && settled) {
                rig.transform.localPosition=Vector3.up*offset;
                shoulder.localRotation=restingArm;
                return;
            }
            rig.transform.localPosition=Vector3.zero;
            if(!dying && state.shortNameHash!=Attack && next!=Attack) {settled=false;return;}
            GroundPlane();
            if (dying)
            {
                // Seat the torso before the weapon. Otherwise the end of the club
                // pushes the entire corpse into the air. Re-evaluate if the elbow moved.
                offset=0;
                for(int pass=0;pass<3;pass++)
                {
                    float contact=Lowest(body,out _);
                    offset=Mathf.Clamp(offset+(.006f-contact)/transform.lossyScale.y,-.6f,.6f);
                    rig.transform.localPosition=Vector3.up*offset;
                    if(!LiftWeapon(.008f,.019f))break;
                    if(Mathf.Abs(Lowest(body,out _)-.006f)<.005f)break;
                }
                restingArm=shoulder.localRotation;
                settled=!blending && state.shortNameHash==Fall && state.normalizedTime>=1f;
                return;
            }
            settled=false;
            LiftWeapon(.045f,.080f);
        }

        bool LiftWeapon(float minimum,float clearance)
        {
            bool changed=false;
            if(!shoulder) shoulder=rig.GetBoneTransform(HumanBodyBones.RightUpperArm);
            // A sword's deep follow-through would put the short Puglin's club below the target.
            // Lift the arm arc around its shoulder, retaining the authored grip and elbow bend.
            for(int pass=0;pass<8;pass++)
            {
                float height=Lowest(weapon,out var tip);
                if(height>=minimum) break;
                var ray=tip-shoulder.position;
                float radius=ray.magnitude;
                if(radius<.01f) break;
                var axis=Vector3.Cross(ray,Vector3.up);
                if(axis.sqrMagnitude<.00001f) axis=-rig.transform.right;
                float desired=Mathf.Clamp((ray.y+clearance-height)/radius,-1f,1f);
                float diff=Mathf.Asin(desired)-Mathf.Asin(Mathf.Clamp(ray.y/radius,-1f,1f));
                shoulder.rotation=Quaternion.AngleAxis(Mathf.Clamp(diff*Mathf.Rad2Deg,0,48),axis.normalized)*shoulder.rotation;
                changed=true;
            }
            return changed;
        }
    }
}
