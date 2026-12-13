using System;
using System.Collections;
using System.Globalization;
using System.Reflection;
using UnityEngine;

namespace NeonDistrict.LivingCity
{
    /// <summary>Optional, cached boundary to the environment-physics owner. No copied prop or impact logic.</summary>
    public static class CityEnvironmentBridge
    {
        public sealed class SignalReference
        {
            public Component Prop { get; internal set; }
            public string StableId { get; internal set; }
            public Vector3 OriginalPosition { get; internal set; }
            internal long Seen;
            internal Collider[] Shapes;
            public bool IsAlive => Prop != null && Prop.gameObject.activeInHierarchy;
            public bool IsOperational => IsAlive && operationalProperty != null && (bool)operationalProperty.GetValue(Prop,null);
            public Rigidbody Body => Prop == null || bodyProperty == null ? null : bodyProperty.GetValue(Prop,null) as Rigidbody;
            public bool ColliderReady
            {
                get
                {
                    if(!IsAlive)return false;
                    // Intact environment posts deliberately have no Rigidbody yet.
                    var shapes=Shapes; if(shapes==null)Shapes=shapes=Prop.GetComponents<Collider>();
                    foreach(var shape in shapes)if(shape!=null&&shape.enabled&&!shape.isTrigger&&shape.gameObject.activeInHierarchy)return true;
                    return false;
                }
            }
        }
        private static bool resolved;
        private static Type systemType,propType,vehicleType;
        private static PropertyInfo propsProperty,operationalProperty,bodyProperty;
        private static FieldInfo kindField,idField;
        private static EventInfo operationalEvent;
        private static object signalKind;
        private static long scan;
        public static bool Available { get { Resolve(); return systemType!=null || propType!=null; } }
        public static bool Compatible { get { Resolve(); return propsProperty!=null&&operationalProperty!=null&&operationalProperty.PropertyType==typeof(bool)&&kindField!=null&&idField!=null&&idField.FieldType==typeof(string)&&signalKind!=null; } }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset(){resolved=false;systemType=propType=vehicleType=null;propsProperty=operationalProperty=bodyProperty=null;kindField=idField=null;operationalEvent=null;signalKind=null;scan=0;}
        private static void Resolve()
        {
            if(resolved)return;resolved=true;
            foreach(var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if(systemType==null)systemType=assembly.GetType("NeonEnvironmentSystem",false);
                if(propType==null)propType=assembly.GetType("NeonEnvironmentProp",false);
                if(vehicleType==null)vehicleType=assembly.GetType("NeonEnvironmentVehicle",false);
            }
            if(systemType!=null)
            {
                propsProperty=systemType.GetProperty("Props",BindingFlags.Public|BindingFlags.Static);
                operationalEvent=systemType.GetEvent("SignalOperationalChanged",BindingFlags.Public|BindingFlags.Static);
            }
            if(propType!=null)
            {
                kindField=propType.GetField("kind",BindingFlags.Public|BindingFlags.Instance);
                idField=propType.GetField("persistentId",BindingFlags.Public|BindingFlags.Instance);
                operationalProperty=propType.GetProperty("IsOperational",BindingFlags.Public|BindingFlags.Instance);
                bodyProperty=propType.GetProperty("Body",BindingFlags.Public|BindingFlags.Instance);
                if(kindField!=null&&kindField.FieldType.IsEnum&&Enum.IsDefined(kindField.FieldType,"Signal"))signalKind=Enum.Parse(kindField.FieldType,"Signal");
            }
        }
        public static bool AddVehicle(GameObject vehicle)
        {
            Resolve();if(vehicle==null||vehicleType==null||!typeof(Component).IsAssignableFrom(vehicleType)||vehicle.GetComponent<Rigidbody>()==null)return false;
            if(vehicle.GetComponent(vehicleType)==null)vehicle.AddComponent(vehicleType);return true;
        }
        public static bool Subscribe(Action<string,bool> handler)
        {
            Resolve();if(operationalEvent==null||operationalEvent.EventHandlerType!=typeof(Action<string,bool>))return false;
            operationalEvent.AddEventHandler(null,handler);return true;
        }
        public static void Unsubscribe(Action<string,bool> handler)
        {
            if(operationalEvent!=null&&operationalEvent.EventHandlerType==typeof(Action<string,bool>))operationalEvent.RemoveEventHandler(null,handler);
        }
        /// <summary>Matches stable authored positions, including props already moved by damage. Missing registrations clear the slot.</summary>
        public static void CollectSignals(Vector3[] positions,SignalReference[] slots)
        {
            Resolve();long stamp=++scan;
            if(Compatible && propsProperty.GetValue(null,null) is IEnumerable registry)
            {
                foreach(var item in registry)
                {
                    var component=item as Component;
                    if(component==null||!component.gameObject.activeInHierarchy||!signalKind.Equals(kindField.GetValue(item)))continue;
                    string id=idField.GetValue(item) as string;
                    Vector3 original=component.transform.position;
                    if(!TryOrigin(id,out original))original=component.transform.position;
                    for(int i=0;i<positions.Length&&i<slots.Length;i++)
                    {
                        Vector3 delta=original-positions[i];delta.y=0f;if(delta.sqrMagnitude>.35f*.35f)continue;
                        // Reject ambiguous duplicate environment ownership instead of creating another physics post.
                        if(slots[i]!=null&&slots[i].Seen==stamp&&slots[i].Prop!=component){slots[i]=new SignalReference{Seen=stamp};continue;}
                        if(slots[i]==null||slots[i].Prop!=component)slots[i]=new SignalReference{Prop=component,StableId=id,OriginalPosition=original};
                        slots[i].Seen=stamp;
                    }
                }
            }
            for(int i=0;i<slots.Length;i++)if(slots[i]!=null&&slots[i].Seen!=stamp)slots[i]=null;
        }
        private static bool TryOrigin(string id,out Vector3 value)
        {
            value=Vector3.zero;if(string.IsNullOrEmpty(id))return false;
            string[] fields=id.Split('/');if(fields.Length!=5||fields[0]!="env1"||fields[1]!="Signal")return false;
            if(!float.TryParse(fields[2],NumberStyles.Float,CultureInfo.InvariantCulture,out float x)||!float.TryParse(fields[3],NumberStyles.Float,CultureInfo.InvariantCulture,out float y)||!float.TryParse(fields[4],NumberStyles.Float,CultureInfo.InvariantCulture,out float z))return false;
            if(float.IsNaN(x)||float.IsNaN(y)||float.IsNaN(z)||float.IsInfinity(x)||float.IsInfinity(y)||float.IsInfinity(z))return false;
            value=new Vector3(x,y,z);return true;
        }
    }
}
