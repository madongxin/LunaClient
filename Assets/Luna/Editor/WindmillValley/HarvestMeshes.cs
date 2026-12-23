using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Luna.Editor.Windmill
{
    // Shared patch meshes. The vertex alpha stores the fraction that bends in the breeze.
    internal sealed class HarvestMeshes
    {
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Color32> colors = new List<Color32>();
        readonly List<int> triangles = new List<int>();
        readonly System.Random rng = new System.Random(1704);
        float R(float a, float b) => Mathf.Lerp(a,b,(float)rng.NextDouble());

        int Add(Vector3 p, Color c, float bend)
        {
            c.a = bend;
            colors.Add(c);
            vertices.Add(p);
            return vertices.Count - 1;
        }

        void Blade(Vector3 a, Vector3 b, Vector3 side, Color bottom, Color top, float bend)
        {
            int v = Add(a-side,bottom,0);
            Add(a+side,bottom,0);
            Add(b,top,bend);
            triangles.Add(v); triangles.Add(v+1); triangles.Add(v+2);
        }

        void Ear(Vector3 a, Vector3 b, Vector3 side, Color gold)
        {
            Vector3 mid = Vector3.Lerp(a,b,.41f);
            var root = gold * .64f;
            int v = Add(a,root,.72f);
            Add(mid+side,gold*.92f,.84f);
            Add(b,gold*1.23f,1);
            Add(mid-side,gold*.76f,.84f);
            triangles.Add(v); triangles.Add(v+1); triangles.Add(v+2);
            triangles.Add(v); triangles.Add(v+2); triangles.Add(v+3);
        }

        public Mesh Create(bool near, bool grassy)
        {
            int nx = grassy ? 17 : near ? 31 : 14;
            int nz = grassy ? 21 : near ? 31 : 16;
            for(int iz=0;iz<nz;iz++)
            for(int ix=0;ix<nx;ix++)
            {
                float x = (ix+R(.04f,.96f))*6f/nx-3;
                float z = (iz+R(.08f,.92f))*6f/nz-3;
                var pos = new Vector3(x,-.23f,z);
                float theta = R(0,6.28f);
                Vector3 side = new Vector3(Mathf.Cos(theta),0,Mathf.Sin(theta));
                Vector3 cross = Vector3.Cross(Vector3.up,side);
                if (grassy)
                {
                    var g = Color.Lerp(new Color(.17f,.29f,.047f),new Color(.56f,.62f,.12f),R(0,1));
                    for(int j=0;j<4;j++)
                    {
                        var dir = (j%2==0 ? side : cross)*(j<2 ? 1 : -1);
                        Blade(pos,pos+Vector3.up*R(.39f,.74f)+dir*R(.04f,.31f),Vector3.Cross(dir,Vector3.up)*.047f,g*.19f,g,.42f);
                    }
                    continue;
                }
                float h = R(1.23f,1.61f);
                float width = near ? .035f : .085f;
                Vector3 tip = pos + new Vector3(R(-.11f,.13f),h,R(-.10f,.11f));
                Vector3 end = tip + Vector3.up*.26f + side*R(-.1f,.1f);
                Color gold = Color.Lerp(new Color(.83f,.366f,.035f),new Color(1,.788f,.24f),R(0,1));
                Blade(pos,end,side*width*1.9f,new Color(.16f,.064f,.014f),gold,1);
                Blade(pos,end,cross*width*1.9f,new Color(.21f,.082f,.011f),gold,1);
                if(near)
                {
                    Blade(pos,tip+side*.27f,cross*.072f,gold*.13f,gold*.79f,.63f);
                    Blade(pos,tip-cross*.3f,side*.061f,gold*.09f,gold*.94f,.74f);
                }
                Ear(tip-Vector3.up*.07f,end,side*width*1.29f,gold);
                Ear(tip-Vector3.up*.07f,end,cross*width*1.29f,gold);
            }
            var m = new Mesh();
            m.SetVertices(vertices); m.SetColors(colors); m.SetTriangles(triangles,0);
            m.bounds = new Bounds(new Vector3(0,.7f,0),new Vector3(7,2.8f,7));
            return m;
        }

        // Distant mist sits behind all the playable landmarks, against the bare mountain range.
        public static Mesh Mist()
        {
            const int count=48;
            var vertices=new Vector3[count*2];
            var indices=new int[count*6];
            for(int n=0;n<count;n++)
            {
                float a=n*2*Mathf.PI/count;
                var p=new Vector3(Mathf.Cos(a)*310,0,Mathf.Sin(a)*310);
                int i=n*2,j=(i+2)%vertices.Length;
                vertices[i]=p+Vector3.down*82;
                vertices[i+1]=p+Vector3.up*224;
                int k=n*6;
                indices[k]=i; indices[k+1]=j; indices[k+2]=i+1;
                indices[k+3]=i+1; indices[k+4]=j; indices[k+5]=j+1;
            }
            return new Mesh{vertices=vertices, triangles=indices};
        }

        // A conforming skin only over the authored area. No modification to height data or TerrainLayers.
        public static Mesh Ground(Terrain t, Vector3 center, System.Func<float,float,Color32> weights)
        {
            const int nx=320, nz=256;
            var v=new Vector3[(nx+1)*(nz+1)];
            var c=new Color32[v.Length];
            var n=new Vector3[v.Length];
            var indices=new int[nx*nz*6];
            int k=0;
            var origin=t.GetPosition();
            var size=t.terrainData.size;
            for(int j=0;j<=nz;j++)
            for(int i=0;i<=nx;i++)
            {
                float x=80+i*.6f,z=176+j*.625f;
                int a=j*(nx+1)+i;
                var p=new Vector3(x,0,z);
                p.y=t.SampleHeight(p)+origin.y+.058f;
                v[a]=p-center;
                c[a]=weights(x,z);
                n[a]=t.terrainData.GetInterpolatedNormal((x-origin.x)/size.x,(z-origin.z)/size.z);
                if(i==nx || j==nz)continue;
                int b=a+nx+1;
                indices[k++]=a;indices[k++]=b;indices[k++]=a+1;
                indices[k++]=a+1;indices[k++]=b;indices[k++]=b+1;
            }
            var m=new Mesh {indexFormat=IndexFormat.UInt32, vertices=v, normals=n, colors32=c, triangles=indices};
            m.RecalculateBounds();
            return m;
        }
    }
}
