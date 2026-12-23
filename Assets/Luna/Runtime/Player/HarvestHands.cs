using UnityEngine;
namespace Luna.Player
{
    // Two hand anchors keep the handle seated on characters with different arm proportions.
    public sealed class HarvestHands : MonoBehaviour
    {
        public Animator actor;
        public Transform implement;
        Transform left,right,leftFinger,rightFinger;
        float orientation;
        float bestAlignment;
        void OnEnable()
        {
            if(!actor || !implement || !actor.isHuman)return;
            orientation=0;
            bestAlignment=0;
            left=actor.GetBoneTransform(HumanBodyBones.LeftHand);
            right=actor.GetBoneTransform(HumanBodyBones.RightHand);
            leftFinger=actor.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
            rightFinger=actor.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
        }

        static Vector3 Palm(Transform wrist,Transform finger)
        {
            return finger ? Vector3.Lerp(wrist.position,finger.position,.86f) : wrist.position;
        }

        void LateUpdate()
        {
            if(!left || !right || !implement || !actor.isActiveAndEnabled)return;
            Vector3 a=Palm(left,leftFinger),b=Palm(right,rightFinger);
            Vector3 d=a-b;
            if(d.sqrMagnitude<.0064f)return;
            // In the bind pose the hands extend sideways. Only the working stroke
            // reliably tells us which palm is nearer the blade on this rig.
            Vector3 grip=(a+b)*.5f;
            float h=grip.y-transform.position.y;
            float along=Vector3.Dot(d.normalized,transform.forward);
            float score=Mathf.Abs(along)*Mathf.InverseLerp(1.72f,.62f,h);
            if(score>bestAlignment)
            {
                bestAlignment=score;
                orientation=along>=0?1:-1;
            }
            if(orientation==0)
            {
                implement.SetPositionAndRotation(grip,Quaternion.LookRotation(transform.right,transform.forward));
                return;
            }
            var head=d.normalized*orientation;
            var blade=Vector3.ProjectOnPlane(Vector3.down,head);
            if(blade.sqrMagnitude<.004f)blade=transform.forward;
            if (h<.96f)
            {
                // Clamp an overly horizontal retargeted swing to the furrow at the bottom.
                float down=Mathf.Clamp((.27f-h)/1.13f,-.6f,.15f);
                var flat=Vector3.ProjectOnPlane(head,Vector3.up).normalized;
                if(flat.sqrMagnitude>.9f)
                    head=Vector3.Slerp(head,flat*Mathf.Sqrt(1-down*down)+Vector3.up*down,
                        Mathf.InverseLerp(.96f,.48f,h));
                blade=Vector3.ProjectOnPlane(Vector3.down,head);
            }
            var rotation=Quaternion.LookRotation(Vector3.Cross(blade,head),head);
            implement.SetPositionAndRotation(grip-head*.15f,rotation);
        }
    }
}
