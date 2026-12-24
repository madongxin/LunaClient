using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace Luna.Editor.Windmill
{
    // Explicit authoring command only. Never run a generator on scene load.
    public sealed partial class WindmillValleyBuilder
    {
        const string ScenePath="Assets/TerrainDemoScene_URP/Scenes/TerrainDemoScene.unity";
        const string RootName="Windmill Valley - Broken Moon";
        const string Dir="Assets/Luna/Content/WindmillValley/";
        const string Prefab=Dir+"WindmillValley.prefab";
        const string Pack="Assets/StylizedWorldsSampler/";
        const string TextureDir=Pack+"Nature/Temperate/Textures/";
        readonly System.Random random=new System.Random(1002);
        readonly Dictionary<string,GameObject> assets = new Dictionary<string,GameObject>();
        readonly List<Vector2> trees=new List<Vector2>();
        readonly List<Vector4> plots=new List<Vector4>();
        Terrain ground;
        GameObject root;
        Transform village, mill, fields, wild;
        Material grain;
        Mesh heads, farHeads, blades;
        float Rand(float a,float b)=>Mathf.Lerp(a,b,(float)random.NextDouble());
        Vector3 At(float x,float z,float dy=0) => new Vector3(x,ground.SampleHeight(new Vector3(x,0,z))+ground.GetPosition().y+dy,z);

        static Transform Group(Transform parent, string name)
        {
            var t=new GameObject(name).transform;
            t.SetParent(parent,false);
            return t;
        }

        GameObject Place(Transform parent,string key,float x,float z,float yaw,float scale=1,float dy=0,bool plant=false)
        {
            if(!assets.TryGetValue(key,out var model))
            {
                var path=Pack+(plant?"Nature":"Structures")+"/Temperate/Prefabs/"+key+".prefab";
                assets[key]=model=AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if(!model)throw new FileNotFoundException(path);
            }
            var o=(GameObject)PrefabUtility.InstantiatePrefab(model,parent);
            var t=o.transform;
            t.SetPositionAndRotation(At(x,z,dy),Quaternion.Euler(0,yaw,0));
            t.localScale=Vector3.one*scale;
            return o;
        }

        static Mesh Store(string name,Mesh value)
        {
            string path=Dir+name+".asset";
            value.name=name;
            var old=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(!old){AssetDatabase.CreateAsset(value,path);return value;}
            EditorUtility.CopySerialized(value,old);Object.DestroyImmediate(value);
            EditorUtility.SetDirty(old);
            return old;
        }

        static Material Mat(string name)
        {
            var shader=AssetDatabase.LoadAssetAtPath<Shader>(Dir+name+".shader");
            if(!shader)throw new InvalidOperationException("Missing "+name);
            if(ShaderUtil.ShaderHasError(shader))
            {
                foreach(var msg in ShaderUtil.GetShaderMessages(shader))Debug.LogError($"[Valley] {name} {msg.file}:{msg.line} {msg.message}");
                throw new InvalidOperationException("Shader "+name);
            }
            string path=Dir+name+".mat";
            var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!mat){mat=new Material(shader); AssetDatabase.CreateAsset(mat,path);}
            mat.enableInstancing=name=="Grain";
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static Renderer Draw(Transform parent, string label, Mesh mesh, Material mat)
        {
            var g=Group(parent,label).gameObject;
            g.AddComponent<MeshFilter>().sharedMesh=mesh;
            var r=g.AddComponent<MeshRenderer>();
            r.sharedMaterial=mat;
            r.shadowCastingMode=ShadowCastingMode.Off;
            r.lightProbeUsage=LightProbeUsage.Off;
            r.reflectionProbeUsage=ReflectionProbeUsage.Off;
            return r;
        }

        // The unbroken route S to N1 to M2 is kept clear. The mill is seen across the lower crofts.
        internal static readonly Vector2[][] Lanes = {
            new[]{new Vector2(179.3f,333),new Vector2(179,308),new Vector2(172,292),new Vector2(157,277),new Vector2(153,269),new Vector2(147,262),new Vector2(131,254),new Vector2(108,244)},
            new[]{new Vector2(97,277),new Vector2(119,274),new Vector2(135,268),new Vector2(147,262),new Vector2(161,258),new Vector2(177,258),new Vector2(192,252),new Vector2(212,252),new Vector2(220,236),new Vector2(236,212),new Vector2(270,201)},
            new[]{new Vector2(164,258),new Vector2(173,254),new Vector2(190,243),new Vector2(206,227),new Vector2(217,218),new Vector2(222,210),new Vector2(236,212),new Vector2(255,223)},
            new[]{new Vector2(115,300),new Vector2(128,284),new Vector2(135,268)},
            new[]{new Vector2(139,264),new Vector2(132,257),new Vector2(114,257),new Vector2(108,244)},
            new[]{new Vector2(153,269),new Vector2(158,275),new Vector2(173,278)}
        };
        static float PathDistance(float x,float z)
        {
            Vector2 p=new Vector2(x,z);
            float min=10000;
            foreach(var route in Lanes)
            for(int j=1;j<route.Length;j++)
            {
                var ab=route[j]-route[j-1];var ap=p-route[j-1];
                float q=Mathf.Clamp01(Vector2.Dot(ap,ab)/ab.sqrMagnitude);
                min=Mathf.Min(min,(ap-ab*q).sqrMagnitude);
            }
            return Mathf.Sqrt(min);
        }
        static float FlatDistance(float x,float z,float u,float v)=>Mathf.Sqrt((x-u)*(x-u)+(z-v)*(z-v));
        Color32 Weights(float x,float z)
        {
            float border=Mathf.Min(Mathf.Min(x-80,272-x),Mathf.Min(z-176,336-z));
            float noise=Mathf.PerlinNoise(x*.21f,z*.21f);
            float d=PathDistance(x,z);
            d=Mathf.Min(d,FlatDistance(x,z,149,264)-2.95f,FlatDistance(x,z,221,206)-4.3f);
            float road=1-Mathf.InverseLerp(1.12f,2.83f,d+(noise-.5f)*1.84f);
            float soil=0;
            foreach(var v in plots)
            {
                float at=Mathf.Max(Mathf.Abs(x-v.x)-v.z,Mathf.Abs(z-v.y)-v.w);
                soil=Mathf.Max(soil,1-Mathf.InverseLerp(-.6f,1.4f,at));
            }
            return new Color(road,soil,Mathf.PerlinNoise(x*.047f,z*.041f),Mathf.Clamp01((border+noise*4-4)/10));
        }
        void Fence(Transform parent,float x,float z,float x1,float z1)
        {
            float dx=x1-x,dz=z1-z;
            int count=Mathf.Max(1,Mathf.RoundToInt(Mathf.Sqrt(dx*dx+dz*dz)/3.16f));
            for(int i=0;i<count;i++)
            {
                float q=(i+.5f)/count;
                var o=Place(parent,"WoodFence_A",x+q*dx,z+q*dz,-Mathf.Atan2(dz,dx)*Mathf.Rad2Deg,1,-.035f);
                var slope=At(x+(i+1)*dx/count,z+(i+1)*dz/count)-At(x+i*dx/count,z+i*dz/count);
                o.transform.rotation=Quaternion.FromToRotation(o.transform.right,slope.normalized)*o.transform.rotation;
                o.transform.localScale=new Vector3(slope.magnitude/3.24f,1,1);
            }
        }
        // Ambient residents use the hero kit's unarmed bodies. No combat, quest or network identity.
        void Resident(Transform parent,string name,bool female,float x,float z,float yaw)
        {
            string folder="Assets/ModularRPGHeroesPBR/Prefabs/BasicCharacters/";
            var actor=AssetDatabase.LoadAssetAtPath<GameObject>(folder+(female?"BasicFemale01.prefab":"BasicMale01.prefab"));
            if(!actor)throw new FileNotFoundException(name);
            var holder=Group(parent,name);
            holder.SetPositionAndRotation(At(x,z,.08f),Quaternion.Euler(0,yaw,0));
            var npc=(GameObject)PrefabUtility.InstantiatePrefab(actor,holder);
            npc.transform.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
            var animator=npc.GetComponentInChildren<Animator>();
            if(animator)
            {
                const string controllerPath=Dir+"Resident.controller";
                var standing=AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(controllerPath);
                if(!standing)
                {
                    const string idle="Assets/ModularRPGHeroesPBR/Animations/NoWeapon/StandingIdle_noWeapon.fbx";
                    var clip=AssetDatabase.LoadAllAssetsAtPath(idle).OfType<AnimationClip>().First(c=>c.name=="StandingIdle_noWeapon");
                    standing=UnityEditor.Animations.AnimatorController.CreateAnimatorControllerAtPathWithClip(controllerPath,clip);
                }
                animator.runtimeAnimatorController=standing;
                animator.applyRootMotion=false;
                animator.cullingMode=AnimatorCullingMode.CullCompletely;
            }
            var rs=npc.GetComponentsInChildren<SkinnedMeshRenderer>().Where(r=>r.enabled && r.sharedMesh).ToArray();
            if(rs.Length==0)throw new InvalidOperationException("Missing resident mesh");
            var bounds=rs[0].bounds;
            foreach(var r in rs) bounds.Encapsulate(r.bounds);
            float h=bounds.size.y;
            if(h<.2f)throw new InvalidOperationException("Resident height");
            npc.transform.localScale*=2.13f/h;
            npc.transform.localPosition+=Vector3.up*((holder.position.y-bounds.min.y)*2.13f/h);
            Dress(holder,npc,name);
            Debug.Log($"[Valley] {name} height={h:F2} localOffset={npc.transform.localPosition}");
        }

        void Buildings()
        {
            Place(village,"Well_A",152.5f,263.6f,194,1f);
            Place(village,"MarketStall_A",147.09f,268.87f,222,1.19f);
            Place(village,"Cart_A",143.22f,267.62f,291,.86f);
            Place(village,"Barrels_A",150,268.78f,194);
            Resident(village,"Produce vendor",true,147.75f,266.37f,214);
            Resident(village,"Well keeper",false,153.28f,261.62f,316);
            Resident(mill,"Miller",false,226.43f,208.2f,273);
            Chimney(Place(village,"Cottage_A",146.68f,274.55f,233,1.04f),false);
            Place(village,"TimberHouse_A",155,286.7f,171,1.08f);
            Chimney(Place(village,"TimberHouse_A",165.8f,270.8f,230,1.06f),true);
            Place(village,"Cottage_A",178,282,222,1.12f);
            Place(village,"Cottage_A",124,266,24,1.11f);
            Chimney(Place(village,"TimberHouse_A",128,242.5f,19,1.07f),true);
            Place(village,"Cottage_A",112,251,145,1.04f);
            Place(village,"Cottage_A",119,286,127,1.15f);
            Place(village,"MarketStall_A",108,247.8f,154,1.12f);
            Place(village,"Cart_A",121,255,98);
            Place(village,"Barrels_A",124,270,-38);
            Place(village,"Barrels_A",162,263.7f,12);
            Place(village,"Signpost_A",159.9f,254.98f,273);
            Place(village,"LanternPost_A",138,270.2f,142);
            Place(village,"LanternPost_A",160,262.4f,206);
            Place(village,"LanternPost_A",130,256,90);
            Place(village,"LanternPost_A",155,279,106);
            Place(village,"LanternPost_A",173.2f,288,265);
            Place(village,"Signpost_A",169,293,116);
            Fence(village,140,279,148,286);
            Fence(village,148,286,157,286);
            Fence(village,121,293,132,281);
            Fence(village,167,292,175,303);
            Fence(village,176,290,185,305);
            Place(mill,"Windmill_A",223.5f,202,309,1.44f);
            Place(mill,"Cart_A",229.6f,206.9f,304,1.07f);
            Place(mill,"Barrels_A",217.7f,203.6f,23);
            Place(mill,"Signpost_A",239.4f,217.6f,286);
            Place(mill,"LanternPost_A",216.6f,207.6f,89);
            Fence(mill,211,205,210,193);Fence(mill,210,193,225,192);
            Fence(mill,231,197,232,205);
            Fence(mill,216,233,223,221);
            Place(mill,"Cart_A",211,256,74,1.15f);
        }
        void Patch(Transform parent,float x,float z,bool meadow)
        {
            var t=Group(parent,meadow?"Grass":"Rye");
            t.position=At(x,z);
            var dx=At(x+3,z)-At(x-3,z);
            var dz=At(x,z+3)-At(x,z-3);
            t.rotation=Quaternion.FromToRotation(Vector3.up,Vector3.Cross(dz,dx).normalized);
            var lod=t.gameObject.AddComponent<LODGroup>();
            var a=Draw(t,"Near",meadow?blades:heads,grain);
            if(meadow)lod.SetLODs(new[]{new LOD(.092f,new[]{a})});
            else
            {
                var b=Draw(t,"Distant",farHeads,grain);
                lod.SetLODs(new[]{new LOD(.159f,new[]{a}),new LOD(.031f,new[]{b})});
            }
            lod.RecalculateBounds();
        }
        void Field(string label,int x,int z,int nx,int nz)
        {
            var t=Group(fields,label);
            plots.Add(new Vector4(x+3*nx,z+3*nz,nx*3,nz*3));
            for(int i=0;i<nx;i++)
                for(int j=0;j<nz;j++) Patch(t,x+i*6+3,z+j*6+3,false);
        }
        void Farmland()
        {
            Field("Lower wheat",140,235,4,3);
            plots.Add(new Vector4(176.2f,240.0f,3.45f,2.75f));
            Field("South croft",141,206,4,3);
            Field("East wheat",171,210,4,4);
            Field("Mill croft",199,195,2,4);
            Field("Upper wheat",181,267,4,2);
            Field("Mill east",239,180,4,3);
            Fence(fields,139,254.5f,151,255.6f);
            Fence(fields,151,255.6f,167,253);
            Fence(fields,167,253,167,238);
            Fence(fields,139,254.5f,139,237);
            Fence(fields,142,230,161,230);
            Fence(fields,139,218,139,208);
            Fence(fields,141,204,158,204);
            Fence(fields,170,236,192,236);
            Fence(fields,197,230,197,212);
            Fence(fields,172,208,191,208);
            Fence(fields,180,265,200,265);
            Fence(fields,237,182,237,197);
            for(int j=0;j<9;j++)
            {
                Patch(fields,138+j*6,255.5f-j*.37f,true);
                Patch(fields,171+j*6,263,true);
            }
            Patch(fields,183,240,true);
            Patch(fields,189,238,true);
            Patch(fields,193,235,true);
            Patch(fields,198,229,true);
            Patch(fields,202,224,true);
            Patch(fields,213,214,true);
            Patch(fields,222,223,true);
            Patch(fields,227,201,true);
            Patch(fields,216,199,true);
            Patch(fields,183,264,true);
            Patch(fields,153,252,true);
            Patch(fields,147,252,true);
            Patch(fields,138,253,true);
            Patch(fields,139,257,true);
            Patch(fields,143,257,true);
            Patch(fields,140,269,true);
            Patch(fields,135.5f,269,true);
            Patch(fields,148,257.6f,true);
            Patch(fields,153,256.45f,true);
        }
        void Tree(string kind,float x,float z,float scale)
        {
            var tree=Place(wild,kind,x,z,Rand(0,360),scale,-.09f,true);
            if((trees.Count%5)<3 && !kind.StartsWith("Pine"))
            foreach(var r in tree.GetComponentsInChildren<MeshRenderer>(true))
            {
                var slots=r.sharedMaterials;
                bool changed=false;
                for(int i=0;i<slots.Length;i++)
                {
                    var src=slots[i];
                    if(!src || !src.name.StartsWith("Leaves_"))continue;
                    string path=Dir+src.name+"_Ochre.mat";
                    var amber=AssetDatabase.LoadAssetAtPath<Material>(path);
                    if(!amber)
                    {
                        amber=new Material(src);
                        amber.SetFloat("_FixedSeason",1);
                        amber.SetFloat("_Season",1.64f);
                        AssetDatabase.CreateAsset(amber,path);
                    }
                    amber.SetFloat("_Season",1.91f);
                    amber.SetColor("_AutumnLight",new Color(1f,.81f,.285f));
                    amber.SetColor("_AutumnDark",new Color(.52f,.28f,.043f));
                    amber.SetColor("_AutumnAlt",new Color(.84f,.48f,.085f));
                    EditorUtility.SetDirty(amber);
                    slots[i]=amber;
                    changed=true;
                }
                if(changed)r.sharedMaterials=slots;
            }
            trees.Add(new Vector2(x,z));
        }
        void Grove()
        {
            Tree("BroadleafTree_A",135.92f,270.6f,1.45f);
            Tree("BirchTree_A",157.4f,266.2f,.84f);
            Tree("BroadleafTree_B",215,187,1.37f);
            Tree("BirchTree_A",248,204,1.22f);
            Tree("OldTree_A",234,236,1.04f);
            Tree("OldTree_A",129,261,.9f);
            Tree("BroadleafTree_B",162,276.4f,.92f);
            Tree("BirchTree_A",169,275.3f,1.08f);
            Tree("BroadleafTree_A",174,265,1.09f);
            Tree("OldTree_A",132,240,1.14f);
            Tree("BroadleafTree_B",171,229,.69f);
            Tree("BirchTree_A",200,263,1.24f);
            Tree("BroadleafTree_A",210,194,.86f);
            Tree("BroadleafTree_B",233,194,1.19f);
            Tree("BirchTree_A",237,196,1.15f);
            Tree("BirchTree_A",216,227,.69f);
            Tree("BroadleafTree_A",181,263,.92f);
            Tree("BirchTree_A",183,264,.76f);
            Tree("BroadleafTree_B",199,242,.69f);
            Tree("BroadleafTree_A",200,220,.72f);
            Tree("BirchTree_A",202.5f,221,.83f);
            Tree("BroadleafTree_A",127,295,1.46f);
            Tree("BirchTree_A",136,291,1.2f);
            for(int n=0;n<58;n++)
            {
                float x=Rand(246,271),z=Rand(178,286);
                if(PathDistance(x,z)<5 || (x<264 && z<203) || trees.Any(p=>(p-new Vector2(x,z)).sqrMagnitude<13))continue;
                Tree(n%4==0?"PineTree_A":n%3==0?"BroadleafTree_B":"BirchTree_A",x,z,Rand(.97f,1.7f));
            }
            for(int i=0;i<205;i++)
            {
                float x=Rand(85,268),z=Rand(182,331);
                if(x>119&&x<245&&z>191&&z<288)continue;
                if(PathDistance(x,z)<6 || FlatDistance(x,z,185,309)<32 || plots.Any(p=>Mathf.Abs(x-p.x)<p.z+3&&Mathf.Abs(z-p.y)<p.w+3))continue;
                if(trees.Any(p=>(p-new Vector2(x,z)).sqrMagnitude<14))continue;
                Tree(i%6==0?"PineTree_A":i%4==0?"BirchTree_A":i%2==0?"BroadleafTree_B":"BroadleafTree_A",x,z,Rand(.66f,1.38f));
            }
            for(int i=0;i<160;i++)
            {
                var p=trees[random.Next(trees.Count)]+new Vector2(Rand(-3.1f,3.1f),Rand(-3.1f,3.1f));
                if(PathDistance(p.x,p.y)<3.2f)continue;
                Place(wild,i%5==0?"Rock_C":i%3==0?"Bush_A":"Bush_B",p.x,p.y,Rand(0,360),Rand(.46f,1.08f),-.06f,true);
            }
            for(int i=0;i<420;i++)
            {
                float x=Rand(113,234),z=Rand(203,288);
                float d=PathDistance(x,z);
                if(d<2.67f||d>5.7f||FlatDistance(x,z,149,264)<7.1f)continue;
                Place(wild,i%6==1?"FlowerClump_Yellow":i%3==0?"MeadowGrass_A":"Wildflowers_White",x,z,Rand(0,360),Rand(.68f,1.65f),.05f,true);
            }
            Place(wild,"Boulder_A",137.6f,268.89f,137,.78f,-.2f,true);
            Place(wild,"Bush_B",137.6f,270,23,.9f,-.06f,true);
            Place(wild,"Bush_A",157,265,93,.81f,-.06f,true);
            Place(wild,"FlowerClump_Yellow",156.6f,264.2f,90,1.4f,.07f,true);
            Place(wild,"Bush_A",161,264,153,1.37f,-.07f,true);
            for(int i=0;i<96;i++)
            {
                float x=Rand(135,217),z=Rand(242,268);
                float d=PathDistance(x,z);
                if(d<2.4f || d>4.35f || FlatDistance(x,z,149,264)<7.2f)continue;
                Place(wild,"Rock_C",x,z,Rand(0,360),Rand(.075f,.25f),.02f,true);
            }
            Place(wild,"Rock_A",138.9f,268.95f,72,.79f,-.1f,true);
            Place(wild,"Rock_A",217,200,127,1.0f,-.1f,true);
            Place(wild,"Rock_A",171.3f,250,2,.7f,-.11f,true);
            Place(wild,"Bush_A",170.3f,249.4f,2,1.24f,-.09f,true);
            Place(wild,"Bush_B",167.4f,247,53,1.2f,-.09f,true);
            Place(wild,"Boulder_A",221,199,44,.66f,-.37f,true);
            Place(wild,"Boulder_A",231,201,144,.78f,-.27f,true);
            Place(wild,"Boulder_A",201,223,144,.51f,-.38f,true);
            Place(wild,"Rock_A",204,222,71,1.16f,-.08f,true);
            Place(wild,"Rock_C",214,211,36,1.65f,-.04f,true);
            Place(wild,"Boulder_A",176,192,202,1.68f,-.48f,true);
            Place(wild,"Boulder_A",172,194,164,.93f,-.39f,true);
            Tree("BroadleafTree_B",168,197,1.49f);
            Tree("BirchTree_A",177,189,1.75f);
            Tree("BroadleafTree_B",190,192,1.31f);
            Tree("BirchTree_A",195,189,1.06f);
            Tree("BroadleafTree_A",201,185,1.27f);
            for(int i=0;i<23;i++)
            {
                float x=Rand(144,240),z=Rand(181,196);
                if((x>=197 && z>193) || trees.Any(p=>(p-new Vector2(x,z)).sqrMagnitude<17))continue;
                Tree(i%3==2?"PineTree_A":"BroadleafTree_A",x,z,Rand(1.11f,1.57f));
            }
            var borders=new[]{new Vector2(165,251.8f),new Vector2(154,252.6f),new Vector2(141,253),
                new Vector2(157.9f,263.7f),new Vector2(135.5f,270.3f),new Vector2(174,251),
                new Vector2(163.5f,263.1f),new Vector2(148.6f,267.2f),new Vector2(155.8f,265.3f),
                new Vector2(195,242.9f),new Vector2(198.9f,225.2f),new Vector2(213.3f,214.5f),
                new Vector2(222.9f,219.9f),new Vector2(230.3f,204),new Vector2(215,202.3f)};
            foreach(var b in borders)
            for(int i=0;i<8;i++)
            {
                float x=b.x+Rand(-2.1f,2.1f),z=b.y+Rand(-1.4f,1.4f);
                if(PathDistance(x,z)<2.75f || FlatDistance(x,z,149,264)<6.3f)continue;
                Place(wild,i%4==0?"FlowerClump_Yellow":i%4==1?"GrassClump_A":"Wildflowers_White",
                    x,z,Rand(0,360),Rand(1.12f,2.1f),.057f,true);
            }
        }

        void Bake()
        {
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            ground=Terrain.activeTerrains.First(t=>t.GetPosition().x==0 && t.GetPosition().z==0);
            Debug.Log($"[Valley] tile={ground.name}, origin={ground.GetPosition()}, detail={ground.terrainData.detailResolution}, trees={ground.terrainData.treeInstanceCount}");
            var original=scene.GetRootGameObjects().FirstOrDefault(r=>r.name==RootName);
            if(original && PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(original)!=Prefab)
                throw new InvalidOperationException("Another village already occupies this root");
            root=new GameObject(RootName);
            root.transform.position=At(148,260);
            var landscape=root.AddComponent<Luna.Player.ValleyLandscape>();
            var terrainData=ground.terrainData;
            int res=landscape.resolution=terrainData.detailResolution;
            var size=terrainData.size;
            var org=landscape.detailOrigin=new Vector2Int((int)(80*res/size.x),(int)(176*res/size.z));
            var area=landscape.detailSize=new Vector2Int(Mathf.CeilToInt(192*res/size.x)+1,Mathf.CeilToInt(160*res/size.z)+1);
            landscape.trim=new byte[area.x*area.y];
            village=Group(root.transform,"01  Duanyue Village");
            fields=Group(root.transform,"02  Wheat fields");
            mill=Group(root.transform,"03  Windmill rise");
            wild=Group(root.transform,"04  Coppices and verges");
            grain=Mat("Grain");
            var skin=Mat("Meadow");
            foreach(var p in new[]{"Grass","Dirt","Forest"})
            {
                var tex=AssetDatabase.LoadAssetAtPath<Texture2D>(TextureDir+"Ground_"+p+"_Albedo.png");
                if(!tex)throw new InvalidOperationException(p);
                skin.SetTexture(p=="Forest"?"_Soil":"_"+p,tex);
            }
            heads=Store("Wheat",new HarvestMeshes().Create(true,false));
            farHeads=Store("WheatLow",new HarvestMeshes().Create(false,false));
            blades=Store("Verges",new HarvestMeshes().Create(true,true));
            Buildings(); Farmland(); Grove(); DetailPass();
            for(int j=0;j<area.y;j++)
            for(int i=0;i<area.x;i++)
            {
                float x=(org.x+i+.5f)*size.x/res, z=(org.y+j+.5f)*size.z/res;
                var shade=Weights(x,z);
                if(shade.r>12 || shade.g>50 || PathDistance(x,z)<4.1f || FlatDistance(x,z,149,264)<10)
                    landscape.trim[j*area.x+i]=1;
            }
            Draw(root.transform,"05  Meadow and lanes",Store("ValleyGround",HarvestMeshes.Ground(ground,root.transform.position,Weights)),skin);
            Draw(root.transform,"06  Distant mist",Store("MistRing",HarvestMeshes.Mist()),Mat("Foothills")).transform.position=At(176,256);
            // Refresh existing prefab in place. Scene and all source terrain assets remain untouched on rebakes.
            if(original)
            {
                PrefabUtility.SaveAsPrefabAsset(root,Prefab,out bool saved);
                if(!saved)throw new InvalidOperationException(Prefab);
                Object.DestroyImmediate(root);
            }
            else
            {
                if(File.Exists(Prefab))throw new InvalidOperationException("Existing village is not in this scene");
                PrefabUtility.SaveAsPrefabAssetAndConnect(root,Prefab,InteractionMode.AutomatedAction,out bool saved);
                if(!saved || !EditorSceneManager.SaveScene(scene))throw new InvalidOperationException("Village save failed");
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[Valley] placed village, fields and windmill");
        }

        public static void Assemble()
        {
            if(!Application.isBatchMode)throw new InvalidOperationException("Run from batch mode with the project closed");
            new WindmillValleyBuilder().Bake();
        }

        public static void BuildVisit()
        {
            Assemble();
            Unity6ProjectCheck.Check();
            var dest=Path.GetFullPath("Builds/ValleyReview");
            Directory.CreateDirectory(dest);
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{
                scenes=new[]{ ScenePath,"Assets/Luna/Scenes/MoonVault.unity" },
                locationPathName=Path.Combine(dest,"FirstFPS.exe"),
                target=BuildTarget.StandaloneWindows64,
                extraScriptingDefines=new[]{"LUNA_WINDMILL_REVIEW"},
                options=BuildOptions.Development|BuildOptions.CompressWithLz4
            });
            if(report.summary.result!=BuildResult.Succeeded)throw new InvalidOperationException("Player build failed");
            foreach(var sub in new[]{"Luna/Protocol","StreamingAssets/Luna"})
            {
                var dir=Path.Combine(dest,"FirstFPS_Data",sub);
                Directory.CreateDirectory(dir);
                File.Copy("Assets/Luna/Protocol/protocol_manifest.json",Path.Combine(dir,"protocol_manifest.json"),true);
            }
            Debug.Log("[Valley] Win64 build OK");
        }
    }
}
