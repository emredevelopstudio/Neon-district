using System;
using System.Collections.Generic;
using UnityEngine;

// One prospectively authored property registry for the new reference world.
// It uses the existing gameplay site's real coordinates. Roads are not moved.
// The four existing body/property reservations stay owned by ExactPoiLayout;
// this adds their accesses and the complete destination yards/mouths.
public static class NeonReferenceWorldReservations
{
    public readonly struct Reservation
    {
        public readonly string Id;public readonly Rect Bounds;
        public Reservation(string id,Rect bounds){Id=id;Bounds=bounds;}
    }
    static IReadOnlyList<Reservation> additional;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]static void Reset()=>additional=null;
    public static IReadOnlyList<Reservation> Additional
    {
        get
        {
            if(additional!=null)return additional;var list=new List<Reservation>
            {
                new Reservation("functional-private-access:home",NeonExactPoiLayout.HomeAccessReservation),
                new Reservation("functional-private-access:workshop",NeonExactPoiLayout.WorkshopAccessReservation),
                new Reservation("functional-private-access:fontanelles",NeonExactPoiLayout.FontanellesAccessReservation),
                new Reservation("functional-private-access:meditation",NeonExactPoiLayout.MeditationAccessReservation)
            };
            foreach(var site in NeonDestinations.All)
            {
                var yard=site.Yard;yard.position+=new Vector2(site.Origin.x,site.Origin.z);list.Add(new Reservation("functional-destination-yard:"+site.Id,yard));
                list.Add(new Reservation("functional-destination-mouth:"+site.Id,Rect.MinMaxRect(site.Origin.x-site.EntryHalfWidth-3,site.Origin.z+4,site.Origin.x+site.EntryHalfWidth+3,site.Origin.z+site.Yard.yMin)));
            }
            list.Add(new Reservation("functional-driftkai-original-second-mouth",Rect.MinMaxRect(-1606.5f,-3686,-1593.5f,-3670)));additional=list.AsReadOnly();return additional;
        }
    }
}
