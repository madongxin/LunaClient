using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Luna.LoginCamp
{
    public sealed partial class LoginCampEnvironment
    {
        // 营地地表细节合并成单个网格。局部随机源不影响战斗、选角或粒子序列。
        void BuildCampDetails()
        {
            var rng = new System.Random(7413);
            float Range(float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());
            var vertices = new List<Vector3>();
            var groups = new List<int>[8];
            for (int i = 0; i < groups.Length; ++i) groups[i] = new List<int>();
            void Triangle(int group, Vector3 a, Vector3 b, Vector3 c)
            {
                int k = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c);
                groups[group].Add(k); groups[group].Add(k+1); groups[group].Add(k+2);
            }
            Vector3 Ground(float x, float z, float h = 0) =>
                new Vector3(x, SampleLocalGroundY(x,z) + h, z);
            void Stone(float x, float z, float radius, float depth, int shade)
            {
                var top = Ground(x, z, depth);
                var edge = new Vector3[7];
                float phase = Range(0, 1);
                for (int i = 0; i < edge.Length; ++i)
                {
                    float angle = phase + i * 2 * Mathf.PI / edge.Length;
                    float size = radius * Range(.8f, 1.15f);
                    edge[i] = Ground(x + Mathf.Cos(angle)*size, z + Mathf.Sin(angle)*size*.7f, depth*.8f);
                }
                for (int i = 0; i < edge.Length; ++i)
                {
                    var a = edge[i];
                    var b = edge[(i+1)%edge.Length];
                    var lowA = a - Vector3.up * (depth+.035f);
                    var lowB = b - Vector3.up * (depth+.035f);
                    Triangle(shade,top,b,a);
                    Triangle(2,a,b,lowB);
                    Triangle(2,a,lowB,lowA);
                }
            }

            // 双列错缝的山径，越接近林线越窄。避开选角区域。
            for (int i = 0; i < 23; i++)
            {
                float z = -2.65f - i*.59f;
                float x = .18f*z + Mathf.Sin(.16f*z)*1.1f;
                for (int side = -1; side <= 1; side += 2)
                    Stone(x + side*.44f + Range(-.12f,.12f), z + Range(-.16f,.16f),
                        Range(.35f,.53f), Range(.045f,.095f),rng.Next(2));
            }
            for (int i = 0; i < 85; i++)
            {
                float angle = Range(0, Mathf.PI*2);
                float d = Range(.85f,2.6f);
                Stone(CampFireLocalPos.x + d*Mathf.Cos(angle),CampFireLocalPos.z + d*Mathf.Sin(angle),
                    Range(.025f,.085f),Range(.015f,.045f),rng.Next(3));
            }

            // 两侧草簇与蓝紫色花冠。用双面三角片而非逐株创建对象。
            for (int i = 0; i < 440; i++)
            {
                float z = Range(-8f, 5.8f);
                float x = Range(-9f, 9f);
                if (z > -2.8f && z < 3.25f && Mathf.Abs(x) < 3.65f) continue;
                if (z < -2.8f && Mathf.Abs(x - .18f*z - Mathf.Sin(.16f*z)*1.1f) < 1.1f) continue;
                if (z > 3.25f && Mathf.Abs(x) < 2.25f) continue;
                float h = Range(.13f,.38f);
                for (int j = 0; j < 12; j++)
                {
                    var p = Ground(x+Range(-.17f,.17f),z+Range(-.17f,.17f),-.025f);
                    var tip = p + new Vector3(Range(-.14f,.14f), h*Range(.5f,1.2f), Range(-.12f,.12f));
                    var tangent = new Vector3(.03f,0,Range(-.035f,.035f));
                    int shade = rng.Next(3,6);
                    Triangle(shade,p-tangent,p+tangent,tip);
                    Triangle(shade,p+tangent,p-tangent,tip);
                    if (j == 0 && i % 3 == 0)
                    {
                        int bloom = i%2 == 0 ? 6 : 7;
                        for (int k = 0; k < 5; k++)
                        {
                            var v = Quaternion.Euler(0,k*72,0)*Vector3.forward;
                            var w = Vector3.Cross(v,Vector3.up)*.026f;
                            var petal = tip + v*.065f + Vector3.up*.035f;
                            Triangle(bloom,tip,petal+w,petal-w);
                            Triangle(bloom,tip,petal-w,petal+w);
                        }
                    }
                }
            }
            var mesh = new Mesh { name = "MoonlitPath", indexFormat = IndexFormat.UInt32 };
            _createdMeshes.Add(mesh);
            mesh.SetVertices(vertices);
            mesh.subMeshCount = groups.Length;
            for (int i=0; i<groups.Length; i++) mesh.SetTriangles(groups[i], i);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            var go = new GameObject("MoonlitPath", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(transform,false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.sharedMaterials = new[]
            {
                MakeLitMat(new Color(.38f,.39f,.48f)), MakeLitMat(new Color(.31f,.32f,.41f)),
                MakeLitMat(new Color(.18f,.18f,.24f)), MakeLitMat(new Color(.11f,.29f,.28f)),
                MakeLitMat(new Color(.18f,.40f,.35f)), MakeLitMat(new Color(.29f,.44f,.29f)),
                MakeUnlitMat(new Color(.55f,.63f,1f)), MakeUnlitMat(new Color(.99f,.77f,.45f))
            };
        }

        public void AddFootShadow(Transform root)
        {
            CreatePrimitive("GroundContact", PrimitiveType.Quad, root, Vector3.up*.022f,
                Quaternion.Euler(90,0,0), new Vector3(2.3f,1.55f,1),
                MakeUnlitMat(new Color(.025f,.016f,.072f,.87f),true,_softGlowTex),false);
        }
    }
}
