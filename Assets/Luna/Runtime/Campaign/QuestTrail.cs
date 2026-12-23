using System;
using UnityEngine;

namespace Luna.Campaign
{
    // This route is a suggestion. A waypoint never emits a campaign operation.
    public sealed class QuestTrail
    {
        readonly Anchor[] nodes;
        readonly QuestStep step;
        public readonly Anchor End;
        public QuestTrail(CampaignData data,string[] ids,int first,int last) {
            nodes=new Anchor[last-first+1];
            for(int i=0;i<nodes.Length;i++) nodes[i]=Array.Find(data.anchors,a=>a.id==ids[i+first]);
            End=nodes[nodes.Length-1];
        }
        public QuestTrail(CampaignData data, QuestStep objective)
        {
            step=objective;
            if (step==null || (step.action=="world_event" && step.id!="P02_DEFEND" && step.id!="P03_TRIAL")) return;
            End=Array.Find(data.anchors,a=>a.id==step.anchor);
            if (End==null || (step.action!="reach" && step.action!="interact")) return;
            var quest=Array.Find(data.quests,q=>q.id==step.quest);
            if (string.IsNullOrEmpty(quest?.route)) return;
            var ids=quest.route.Split('>');
            var last=Array.IndexOf(ids,End.id);
            int start=0;
            if (step.order>1)
            {
                var before=Array.Find(data.quest_steps,s=>s.quest==step.quest && s.order+1==step.order);
                if (before!=null) start=Array.IndexOf(ids,before.anchor);
            }
            if (start<0 || last<=start+1) return;
            var path=new Anchor[last-start+1];
            for (int i=0; i<path.Length; i++)
            {
                path[i]=Array.Find(data.anchors,a=>a.id==ids[start+i]);
                if (path[i]==null) return;
            }
            nodes=path;
        }

        public static Vector2 Flat(Vector3 v) => new Vector2(v.x,v.z);
        public Anchor Next(Vector3 player)
        {
            if (nodes==null) return End;
            // Reproject after a detour, line change or reconnect. Never lead the player
            // back to a turn if already closer to the interaction than that turn is.
            var p=Flat(player);
            var goal=Flat(End.Position);
            float remaining=(goal-p).sqrMagnitude;
            int next=nodes.Length-1;
            float closest=float.MaxValue;
            for (int i=1; i<nodes.Length; ++i)
            {
                var a=Flat(nodes[i-1].Position);
                var b=Flat(nodes[i].Position);
                var v=b-a;
                var t=Mathf.Clamp01(Vector2.Dot(p-a,v)/Mathf.Max(.01f,v.sqrMagnitude));
                float offset=(p-a-v*t).sqrMagnitude;
                if (offset>closest) continue;
                closest=offset;
                next=i;
            }
            while (next<nodes.Length-1)
            {
                var turn=Flat(nodes[next].Position);
                float radius=Mathf.Max(3.5f,nodes[next].radius+1);
                if ((turn-p).sqrMagnitude>radius*radius && (turn-goal).sqrMagnitude<remaining &&
                    Vector2.Dot(turn-p,goal-p)>0) break;
                ++next;
            }
            return nodes[next];
        }

        public string Label(Anchor node)
        {
            if(step.id=="C101_SEARCH") return node.id=="HOOF_FORK"?"泥中蹄印":node.label;
            if(step.id=="C102_MEET") {
                if(node.id=="OLD_WATCH" || node.id=="FLOWER_CART") return node.label;
                return node.id=="R_13" || node.id=="R_14" ? "前往旧岗" :
                    node.id=="R_15" || node.id=="R_16" || node.id=="R_17" ? "岗北小道" : "穿过田埂";
            }
            if(step.id=="C101_TRAIL") return node.id=="HOOF_FORK"?"蹄印岔口":"村东花径";
            switch (node.id)
            {
                case "R_36": return "北口木栅";
                case "R_01": return "进村小路";
                case "R_37": return "路灯转角";
                case "R_38": return "集市小径";
                case "KEEPER": return "村井";
                case "WELL_ANVIL": return "井边铁砧";
                case "BIRD_STEP": return "跟上小望";
                case "R_02": return "麦田小路";
                case "R_03": return "麦田出口";
                case "R_04": return "上坡小径";
                case "WIND_SLOPE": return "风车坡 · 断旗";
                case "R_05": return "旧岗山道";
                case "R_06": return "哨所前路";
                case "OUTPOST": return "旧哨所";
                case "BACK_LATCH": return "背面木闩";
                case "R_07": return "哨所后门";
                case "R_08": return "回村捷径";
                case "R_09": case "R_10": return "村井小路";
                case "GRAIN_CART": return step.action=="dialogue" ? "送货人" : "粮车";
                default: return node.label;
            }
        }

        public string Prompt(Anchor node, float distance, bool near, bool locked)
        {
            switch (step.id)
            {
                case "P01_KNOCK":
                    if (near) return "母亲的暗号是两响。点「回敲一下」";
                    if (node.id=="R_36") return "按 W 前进，按住鼠标右键转动视角";
                    if (node.id=="R_01") return "从两排木栅之间进村";
                    if (node.id=="R_37") return "沿着路灯走，前面就是集市";
                    if (node.id=="R_38") return "听，两声铁响！去井边看看";
                    if (node.id=="KEEPER") return "井旁有人守着母亲留下的旧护腕";
                    return distance<9 ? "听见两声铁响了吗？靠近铁砧回应" : "循着铁响，去井边找旧护腕";
                case "P01_FOLLOW": return "护腕亮了！跟着小望，它会等你";
                case "P01_SLIME":
                    if (locked) return distance>3 ? "靠近目标，按 1 攻击，按 X 翻滚" : "按 1 攻击，按 X 翻滚躲开反击";
                    return distance>16 ? "跟着小望，找金色标记的史莱姆" : "点「锁定史莱姆」，靠近后按 1 攻击";
                case "P02_ARRIVE": return "有人呼救！沿麦田小路赶到粮车旁";
                case "P02_BRIEF": return near ? "点「与送货人交谈」了解险情" : "回到粮车旁，询问送货人";
                case "P02_DEFEND": return "返回麦田的粮车旁继续救援";
                case "P03_WIND": return "送货人：谢谢你！去风车坡找断旗";
                case "P03_POST": return "旗上也有月牙。沿山道前往旧哨所";
                case "P03_TRIAL": return "回旧哨所，进入单人试炼";
                case "P03_LATCH": return near ? "点「松开木闩」，开启回村捷径" : "瑟恩获救了！沿后路去松开木闩";
                case "P04_FORGE": return near?"点「修复武器」查看强化效果":"返回村井，靠近铁砧";
                case "C101_TRAIL": return "沿着逆风飘来的花瓣去找蹄印";
                case "P04_RETURN": return "带锻印回到村井，寻找母亲的地图";
                default: return step.text;
            }
        }
    }

    public static class StoryPlacement
    {
        // Place the opening on the actual outgoing trail; the latch itself
        // stays on the outpost side, at the server-authoritative interaction.
        public static Vector3 Passage(Vector3 latch,Vector3 turn)
        {
            var path=turn-latch;
            path.y=0;
            return latch+path.normalized*3.2f;
        }

        public const string KeeperModel="Well keeper";
        public const string CourierModel="Produce vendor";
        public static Vector3 Position(string id,Anchor spot)
        {
            if (id=="COURIER")
                return spot.Position+Quaternion.Euler(0,spot.yaw-90,0)*new Vector3(-.95f,.09f,1.4f);
            return spot.Position+Vector3.up*(id=="WELL_KEEPER" ? .08f : 0);
        }

        public static Quaternion Rotation(string id, Anchor spot) =>
            Quaternion.Euler(0,spot.yaw+(id=="COURIER"?175:0),0);
    }
}
