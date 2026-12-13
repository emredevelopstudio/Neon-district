using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

// Scan the Firebase dictionary envelope; Unity parses each unchanged pose.
// No reflection-heavy DataContract graph is needed for every room update.
internal sealed class NeonPresenceRoomReader
{
    [Serializable] sealed class Payload { public NeonVillaPresence.Peer[] items; }
    readonly StringBuilder buffer=new StringBuilder(8192);
    readonly List<string> keys=new List<string>(32);
    readonly List<byte> modes=new List<byte>(32);
    readonly HashSet<string> unique=new HashSet<string>();
    internal bool TryRead(string json,out Dictionary<string,NeonVillaPresence.Peer> result)
    {
        result=null;if(json==null||json.Length>131072)return false;
        keys.Clear();modes.Clear();unique.Clear();buffer.Clear();buffer.Append("{\"items\":[");int at=0;Skip(json,ref at);
        if(json.Substring(at).Trim()=="null"){result=new Dictionary<string,NeonVillaPresence.Peer>();return true;}
        if(at>=json.Length||json[at++]!='{')return false;Skip(json,ref at);
        if(at<json.Length&&json[at]=='}'){at++;Skip(json,ref at);if(at!=json.Length)return false;result=new Dictionary<string,NeonVillaPresence.Peer>();return true;}
        bool closed=false;
        while(at<json.Length)
        {
            Skip(json,ref at);if(keys.Count>=32||at>=json.Length||json[at++]!='"')return false;
            int start=at;while(at<json.Length&&IsHex(json[at]))at++;
            if(at-start!=32||at>=json.Length||json[at++]!='"')return false;
            string key=json.Substring(start,32);if(!unique.Add(key))return false;
            Skip(json,ref at);if(at>=json.Length||json[at++]!=':')return false;Skip(json,ref at);start=at;
            byte mode=0;
            if(at+4<=json.Length&&string.CompareOrdinal(json,at,"null",0,4)==0)at+=4;
            else
            {
                if(at>=json.Length||json[at]!='{')return false;
                mode=1;
                int depth=0,token=0;bool quoted=false,escaped=false;
                do
                {
                    char c=json[at++];
                    if(quoted)
                    {
                        if(escaped)escaped=false;else if(c=='\\')escaped=true;
                        else if(c=='"')
                        {
                            quoted=false;
                            if(depth==1&&IsDriveKey(json,token,at-1))
                            {
                                int value=at;Skip(json,ref value);
                                if(value<json.Length&&json[value++]==':')
                                {Skip(json,ref value);mode=(byte)(value<json.Length&&json[value]=='{'?3:1);}
                            }
                        }
                    }
                    else if(c=='"'){quoted=true;token=at;}
                    else if(c=='{'||c=='[')depth++;else if(c=='}'||c==']')depth--;
                }while(at<json.Length&&(depth>0||quoted));
                if(depth!=0||quoted)return false;
            }
            if(keys.Count>0)buffer.Append(',');buffer.Append(json,start,at-start);keys.Add(key);modes.Add(mode);
            Skip(json,ref at);if(at>=json.Length)return false;char end=json[at++];
            if(end=='}'){closed=true;break;}if(end!=',')return false;
        }
        Skip(json,ref at);if(!closed||at!=json.Length)return false;buffer.Append("]}");
        try
        {
            var parsed=JsonUtility.FromJson<Payload>(buffer.ToString());if(parsed?.items==null||parsed.items.Length!=keys.Count)return false;
            var next=new Dictionary<string,NeonVillaPresence.Peer>(keys.Count);
            for(int i=0;i<keys.Count;i++)
            {
                if(modes[i]==0)continue;
                var peer=parsed.items[i];if(peer==null)return false;
                // JsonUtility materializes inline classes even when Firebase
                // omits/nulls them. Preserve the wire distinction: no drive
                // object means a pedestrian, never an empty driving pose.
                if(modes[i]==1)peer.drive=null;
                next.Add(keys[i],peer);
            }
            result=next;return true;
        }
        catch(ArgumentException){return false;}
    }
    static void Skip(string s,ref int at){while(at<s.Length&&char.IsWhiteSpace(s[at]))at++;}
    static bool IsDriveKey(string s,int start,int end)
    {
        const string key="drive";int letter=0;
        while(start<end&&letter<key.Length)
        {
            char c=s[start++];
            if(c=='\\')
            {
                if(start+5>end||s[start++]!='u')return false;
                int code=0;
                for(int i=0;i<4;i++){int digit=Hex(s[start++]);if(digit<0)return false;code=code*16+digit;}
                c=(char)code;
            }
            if(c!=key[letter++])return false;
        }
        return start==end&&letter==key.Length;
    }
    static int Hex(char c)=>c>='0'&&c<='9'?c-'0':c>='a'&&c<='f'?c-'a'+10:c>='A'&&c<='F'?c-'A'+10:-1;
    static bool IsHex(char c)=>(c>='0'&&c<='9')||(c>='a'&&c<='f');
}
