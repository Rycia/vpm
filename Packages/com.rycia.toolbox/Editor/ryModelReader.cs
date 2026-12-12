using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;

namespace Rycia.Toolbox
{
    // Read only static polygon data. No external references, materials, scripts or animation evaluation.
    internal sealed class Geometry
    {
        public readonly List<float> points = new();
        public readonly List<int> triangles = new();
        private readonly Limits limits;
        private readonly CancellationToken cancel;
        private readonly System.Diagnostics.Stopwatch watch=System.Diagnostics.Stopwatch.StartNew();
        private int objects;
        private Geometry(Limits limits,CancellationToken cancel) { this.limits=limits; this.cancel=cancel; }
        private void Guard(bool valid=true)
        {
            cancel.ThrowIfCancellationRequested();
            if (!valid || watch.Elapsed.TotalSeconds>limits.seconds || objects>limits.objects ||
                points.Count/3>limits.vertices || triangles.Count>limits.vertices*12 ||
                points.Count*32L+triangles.Count*12L>limits.memoryMB*524288L) throw new InvalidDataException();
        }
        public static Geometry Parse(byte[] bytes,string file,Limits limits,CancellationToken token)
        {
            var mesh=new Geometry(limits,token);
            mesh.Guard(bytes.Length<=Math.Min(limits.fileMB,limits.memoryMB/3)*1048576L);
            using var stream=new MemoryStream(bytes,false);
            if (file.EndsWith(".obj",StringComparison.OrdinalIgnoreCase)) mesh.Obj(stream);
            else if (file.EndsWith(".fbx",StringComparison.OrdinalIgnoreCase)) mesh.Fbx(new BinaryReader(stream));
            else throw new InvalidDataException();
            mesh.Guard(mesh.triangles.Count>0);
            return mesh;
        }
        private void Point(float v)
        {
            if (float.IsNaN(v) || Math.Abs(v)>1e8f) throw new InvalidDataException();
            points.Add(v);
        }
        private void Polygon(int index,int start,ref int first,ref int last)
        {
            if (index<start || index>=points.Count/3) throw new InvalidDataException();
            if (first<0) first=index;
            else
            {
                if (last>=0) { triangles.Add(first); triangles.Add(index); triangles.Add(last); }
                last=index;
            }
        }
        private void Obj(Stream stream)
        {
            using var reader=new StreamReader(stream);
            string line;
            while ((line=reader.ReadLine())!=null)
            {
                Guard(line.Length<=65536);
                if (line.Length<2 || !char.IsWhiteSpace(line[1])) continue;
                if (line[0]=='o') objects++;
                if (line[0]!='v' && line[0]!='f') continue;
                var fields=line.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
                if (line[0]=='v')
                    for (int i=1;i<=3;i++) Point(float.Parse(fields[i],CultureInfo.InvariantCulture)*(i==1 ? -1 : 1));
                else
                {
                    int first=-1,last=-1;
                    for (int i=1;i<fields.Length && !fields[i].StartsWith("#");i++)
                    {
                        int raw=int.Parse(fields[i].Split('/')[0],CultureInfo.InvariantCulture);
                        Polygon(raw<0 ? points.Count/3+raw : raw-1,0,ref first,ref last);
                    }
                }
            }
        }
        private void Fbx(BinaryReader input)
        {
            Guard(Encoding.ASCII.GetString(input.ReadBytes(23)).StartsWith("Kaydara FBX Binary"));
            bool wide=input.ReadUInt32()>=7500;
            long Number() => wide ? input.ReadInt64() : input.ReadUInt32();
            var stream=input.BaseStream;
            void Nodes(long end,int depth,int start)
            {
                while (stream.Position+(wide?25:13)<=end)
                {
                    Guard();
                    long next=Number();
                    if (next==0) return;
                    Number();
                    long size=Number();
                    string name=Encoding.ASCII.GetString(input.ReadBytes(input.ReadByte()));
                    Guard(next<=end && next>stream.Position && size>=0 && size<=next-stream.Position);
                    if ((depth==0 && name=="Objects") || (depth==1 && name=="Geometry"))
                    {
                        stream.Position+=size;
                        // Shape keys also use Geometry/Vertices. Only polygon meshes end with the Mesh class string.
                        bool polygon=depth==0;
                        if (depth==1 && size>=9)
                        {
                            stream.Position-=9;
                            polygon=input.ReadByte()=='S' && input.ReadInt32()==4 &&
                                Encoding.ASCII.GetString(input.ReadBytes(4))=="Mesh";
                        }
                        if (polygon) Nodes(next,depth+1,points.Count/3);
                    }
                    else if (depth==2 && (name=="Vertices" || name=="PolygonVertexIndex"))
                    {
                        bool vertex=name=="Vertices";
                        char type=(char)input.ReadByte();
                        int count=input.ReadInt32(),encoding=input.ReadInt32(),length=input.ReadInt32();
                        Guard(length>=0 && length<=next-stream.Position && count>0 &&
                            (vertex ? (type=='d'||type=='f') && count%3==0 && count/3+points.Count/3<=limits.vertices :
                            type=='i' && count<=limits.vertices*12) && (encoding==0 || encoding==1 && length>=6));
                        if (vertex) objects++;
                        byte[] array=input.ReadBytes(length);
                        using var data=new MemoryStream(array,false);
                        if (encoding==1) data.Position=2; // zlib header, followed by raw deflate
                        using var deflate=encoding==1 ? new DeflateStream(data,CompressionMode.Decompress) : null;
                        using var values=new BinaryReader((Stream)deflate ?? data);
                        int first=-1,last=-1;
                        for (int i=0;i<count;i++)
                        {
                            if ((i&1023)==0) Guard();
                            if (vertex) Point((type=='d' ? (float)values.ReadDouble() : values.ReadSingle())*(i%3==0 ? -1 : 1));
                            else
                            {
                                int raw=values.ReadInt32();
                                Polygon(checked(start+(raw<0 ? ~raw : raw)),start,ref first,ref last);
                                if (raw<0) first=last=-1;
                            }
                        }
                        Guard(first==-1);
                    }
                    stream.Position=next;
                }
            }
            Nodes(stream.Length,0,0);
        }
    }
}
