using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace StadiumDuo
{
    public sealed partial class Duo
    {
        float nextPose;
        byte localSlot;
        static readonly Color[] Uniform={
            new Color(1f,.49f,.07f),new Color(.12f,.75f,1f),
            new Color(.49f,.88f,.24f),new Color(1f,.28f,.47f)
        };
        readonly Dictionary<ulong,Avatar> avatars=new Dictionary<ulong,Avatar>();
        void AddAvatar(ulong id,string name,byte slot)
        {
            if(avatars.TryGetValue(id,out var a) && a.Slot==slot) return;
            RemoveAvatar(id);
            if(avatars.Count>=Capacity-1) throw new InvalidDataException("Party full");
            avatars.Add(id,new Avatar(name,slot));
        }
        void RemoveAvatar(ulong id)
        {
            if(!avatars.TryGetValue(id,out var a))return;
            avatars.Remove(id);a.Dispose();
        }
        void DropAvatars()
        {
            foreach(var a in avatars.Values) a.Dispose();
            avatars.Clear();
        }
        void TickPose()
        {
            if (clock>=nextPose)
            {
                nextPose=clock+.04f;
                var cam=Camera.main;
                Send(Op.Pose,w=>{
                    w.Write(self);w.Vec(player.transform.position);w.Write(player.transform.eulerAngles.y);
                    w.Write(cam?Mathf.DeltaAngle(0,cam.transform.eulerAngles.x):0f);
                    w.Write(tool && tool.IsUsing); w.Vec(tool && tool.HasTarget ? tool.TargetPoint : player.transform.position+player.transform.forward);
                },false);
            }
            foreach(var a in avatars.Values) a.Animate(clock,player.transform.position);
        }
        void ReceivePose(Peer p,BinaryReader r)
        {
            ulong id=r.ReadUInt64();
            if ((owner && id!=p.Id) || id==self || !avatars.TryGetValue(id,out var a)) return;
            a.Read(r,Now);
            if(owner) Send(Op.Pose,w=>{w.Write(id);a.Write(w);},false,p);
        }

        sealed class Avatar
        {
            internal readonly string Name;
            internal readonly byte Slot;
            internal Avatar(string name,byte slot) {Name=name;Slot=slot;}
            float lastPose, phase, pitch, yaw;
            bool burning, hasPose;
            Vector3 position, target;
            GameObject avatar, flame;
            Transform head, arm;
            readonly Transform[] legs = new Transform[2];
            readonly List<Material> clothing = new List<Material>();
            internal void Animate(float clock,Vector3 localPosition)
            {
                if (!avatar || !hasPose) return;
                Vector3 delta=position-avatar.transform.position;
                float t=1-Mathf.Exp(-16*Time.unscaledDeltaTime);
                bool visible=clock-lastPose<3 && (position-localPosition).sqrMagnitude>.30f;
                avatar.SetActive(visible);
                if(!visible) return;
                avatar.transform.position=delta.sqrMagnitude>16 ? position : avatar.transform.position+delta*t;
                avatar.transform.rotation=Quaternion.Slerp(avatar.transform.rotation,Quaternion.Euler(0,yaw,0),t);
                float speed=Mathf.Clamp01(delta.magnitude*3.2f);
                phase+=Time.unscaledDeltaTime*10;
                head.localRotation=Quaternion.Euler(Mathf.Clamp(pitch,-48,48),0,0);
                arm.localRotation=Quaternion.Euler(50+Mathf.Clamp(pitch,-55,65),0,0);
                for(int i=0;i<2;i++) legs[i].localRotation=Quaternion.Euler((i==0?1:-1)*Mathf.Sin(phase)*speed*27,0,0);
                var point=arm.TransformPoint(new Vector3(0,-.17f,.86f));
                var dir=target-point; float length=Mathf.Min(dir.magnitude,2.1f);
                flame.SetActive(burning && length>.01f);
                if (burning && length>.01f)
                {
                    flame.transform.position=point+dir.normalized*(length*.5f);
                    flame.transform.rotation=Quaternion.LookRotation(dir);
                    float width=.065f+.02f*Mathf.Sin(55*clock);
                    flame.transform.localScale=new Vector3(width,width,length);
                }
            }
            internal void Read(BinaryReader r,float now)
            {
                position=r.Vec(); yaw=r.Number(361); pitch=r.Number(361); burning=r.ReadBoolean(); target=r.Vec();
                lastPose=now;
                if(!hasPose) { hasPose=true; MakeAvatar(); }
            }
            internal void Write(BinaryWriter w)
            {
                w.Vec(position);w.Write(yaw);w.Write(pitch);w.Write(burning);w.Vec(target);
            }
            internal void Dispose()
            {
                if(avatar) Destroy(avatar);
                foreach(var m in clothing) if(m) Destroy(m);
                clothing.Clear(); hasPose=false;
            }
            Material Fabric(Shader shader,Color color)
            {
                var m=new Material(shader);
                if(m.HasProperty("_BaseColor")) m.SetColor("_BaseColor",color);
                if(m.HasProperty("_Color")) m.SetColor("_Color",color);
                if(m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness",.27f);
                clothing.Add(m); return m;
            }
            static Transform Joint(Transform parent,Vector3 p)
            {
                var t=new GameObject("Joint").transform; t.SetParent(parent,false);t.localPosition=p;return t;
            }
            static GameObject Part(Transform parent,Material mat,Vector3 p,Vector3 size,PrimitiveType type=PrimitiveType.Cube)
            {
                var obj=GameObject.CreatePrimitive(type);
                obj.layer=2;
                var c=obj.GetComponent<Collider>(); if(c) {c.enabled=false;Destroy(c);}
                obj.transform.SetParent(parent,false);obj.transform.localPosition=p;obj.transform.localScale=size;
                var renderer=obj.GetComponent<MeshRenderer>();renderer.sharedMaterial=mat;renderer.shadowCastingMode=ShadowCastingMode.Off;
                return obj;
            }
            void MakeAvatar()
            {
                var shader=Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Unlit") ??
                    Shader.Find("Standard") ?? Shader.Find("Sprites/Default");
                if(!shader) { I.Log("No compatible avatar shader"); return; }
                try
                {
                    var suit=Fabric(shader,new Color(.05f,.24f,.32f)); var rubber=Fabric(shader,new Color(.055f,.08f,.1f));
                    var trim=Fabric(shader,new Color(.87f,.99f,.94f)); var hi=Fabric(shader,Uniform[Slot]);
                    var visor=Fabric(shader,new Color(.08f,.53f,.66f));
                    avatar=new GameObject("Stadium Duo • partner");
                    Transform root=avatar.transform; root.position=position;
                    Part(root,suit,new Vector3(0,1.08f,0),new Vector3(.43f,.6f,.29f));
                    Part(root,hi,new Vector3(0,1.23f,0),new Vector3(.46f,.34f,.31f));
                    Part(root,trim,new Vector3(0,1.16f,0),new Vector3(.47f,.055f,.32f));
                    Part(root,rubber,new Vector3(0,.88f,0),new Vector3(.47f,.095f,.32f));
                    Part(root,hi,new Vector3(0,1.18f,-.21f),new Vector3(.23f,.27f,.23f),PrimitiveType.Capsule);
                    head=Joint(root,new Vector3(0,1.57f,0));
                    Part(head,rubber,Vector3.zero,new Vector3(.35f,.38f,.34f),PrimitiveType.Sphere);
                    Part(head,visor,new Vector3(0,.01f,.115f),new Vector3(.32f,.16f,.16f),PrimitiveType.Sphere);
                    Part(head,hi,new Vector3(0,.14f,0),new Vector3(.4f,.22f,.39f),PrimitiveType.Sphere);
                    Part(head,hi,new Vector3(0,.095f,.05f),new Vector3(.43f,.035f,.43f),PrimitiveType.Cylinder);
                    for (int i=0;i<2;i++)
                    {
                        float sign=i*2-1;
                        var thigh=legs[i]=Joint(root,new Vector3(sign*.118f,.83f,0));
                        Part(thigh,suit,new Vector3(0,-.33f,0),new Vector3(.19f,.67f,.235f));
                        Part(thigh,trim,new Vector3(0,-.55f,0),new Vector3(.20f,.052f,.24f));
                        Part(thigh,rubber,new Vector3(0,-.73f,.025f),new Vector3(.21f,.19f,.32f));
                        var sleeve=Joint(root,new Vector3(sign*.3f,1.3f,0));
                        Part(sleeve,suit,new Vector3(0,-.21f,0),new Vector3(.161f,.44f,.19f));
                        Part(sleeve,hi,new Vector3(0,-.32f,0),new Vector3(.17f,.075f,.2f));
                        Part(sleeve,rubber,new Vector3(0,-.48f,0),new Vector3(.166f,.18f,.18f));
                        if(i==1) arm=sleeve;
                    }
                    var nozzle=Joint(arm,new Vector3(0,-.48f,.05f));
                    nozzle.localRotation=Quaternion.Euler(-50,0,0);
                    Part(nozzle,rubber,new Vector3(0,0,.19f),new Vector3(.1f,.12f,.45f));
                    Part(nozzle,hi,new Vector3(0,0,.38f),new Vector3(.118f,.13f,.095f));
                    flame=Part(root,hi,Vector3.zero,Vector3.one,PrimitiveType.Sphere);
                    I.Log("Partner rendered • "+shader.name);
                }
                catch(System.Exception e)
                {
                    I.Log("Avatar unavailable • "+e.Message);
                    Dispose(); hasPose=true;
                }
            }
        }
    }
}
