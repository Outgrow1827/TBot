using Microsoft.VisualStudio.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Dynamic;
using System.IO;
using System.Linq;
using System.Text;
using Tbot.Common.Extensions;

namespace Tbot.Common.Settings {
	public class ConfigObject : DynamicObject, IDictionary<string, object> {
		internal Dictionary<string, object> Members = new();

		#region IEnumerable implementation

		public IEnumerator GetEnumerator() {
			return Members.GetEnumerator();
		}

		#endregion

		#region IEnumerable implementation

		IEnumerator<KeyValuePair<string, object>> IEnumerable<KeyValuePair<string, object>>.GetEnumerator() {
			return Members.GetEnumerator();
		}

		#endregion

		public static ConfigObject FromExpando(ExpandoObject e) {
			var edict = e as IDictionary<string, object>;
			var c = new ConfigObject();
			var cdict = (IDictionary<string, object>) c;

			// this is not complete. It will, however work for JsonFX ExpandoObjects which consists only of primitive types,
			// ExpandoObject or ExpandoObject [] but won't work for generic ExpandoObjects which might include collections etc.
			foreach (var kvp in edict) // recursively convert and add ExpandoObjects
				switch (kvp.Value) {
					case ExpandoObject o:
						cdict.Add(kvp.Key, FromExpando(o));
						break;
					case ExpandoObject[] _:
						cdict.Add(kvp.Key, (from ex in (ExpandoObject[]) kvp.Value select FromExpando(ex)).ToArray());
						break;
					default:
						cdict.Add(kvp.Key, kvp.Value);
						break;
				}
			return c;
		}

		public override bool TryGetMember(GetMemberBinder binder, out object result) {
			result = Members.ContainsKey(binder.Name) ? Members[binder.Name] : new NullExceptionPreventer();

			return true;
		}

		public override bool TrySetMember(SetMemberBinder binder, object value) {
			if (Members.ContainsKey(binder.Name))
				Members[binder.Name] = value;
			else
				Members.Add(binder.Name, value);
			return true;
		}

		public override string ToString() {
			return JsonConvert.SerializeObject(Members);
		}

		public static implicit operator ConfigObject(ExpandoObject exp) {
			return FromExpando(exp);
		}

		#region casts

		public static implicit operator bool(ConfigObject c) {
			// we want to test for a member:
			// if (config.SomeMember) { ... }
			//
			// instead of:
			// if (config.SomeMember != null) { ... }

			// we return always true, because a NullExceptionPreventer is returned when member
			// does not exist
			return true;
		}

		#endregion

		#region ICollection implementation

		public void Add(KeyValuePair<string, object> item) {
			Members.Add(item.Key, item.Value);
		}

		public void Clear() {
			Members.Clear();
		}

		public bool Contains(KeyValuePair<string, object> item) {
			return Members.ContainsKey(item.Key) && Members[item.Key] == item.Value;
		}

		public void CopyTo(KeyValuePair<string, object>[] array, int arrayIndex) {
			throw new NotImplementedException();
		}

		public bool Remove(KeyValuePair<string, object> item) {
			throw new NotImplementedException();
		}

		public int Count => Members.Count;

		public bool IsReadOnly => throw new NotImplementedException();

		#endregion

		#region IDictionary implementation

		public void Add(string key, object value) {
			Members.Add(key, value);
		}

		public bool ContainsKey(string key) {
			return Members.ContainsKey(key);
		}

		public bool Remove(string key) {
			return Members.Remove(key);
		}

		public object this[string key] {
			get => Members[key];
			set => Members[key] = value;
		}

		public ICollection<string> Keys => Members.Keys;

		public ICollection<object> Values => Members.Values;

		public bool TryGetValue(string key, out object value) {
			return Members.TryGetValue(key, out value);
		}

		#endregion
	}
}
