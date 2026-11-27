using System;
using System.IO;
using System.Reflection;

namespace LinqToDB.Internal.Remote
{
	/// <summary>
	/// Resolves a type a remote server named, on the client, among the assemblies the client has already loaded: the name
	/// cannot make the client load an assembly. A core library name maps to the client's own, as a server may run on
	/// another runtime.
	/// </summary>
	internal static class LoadedTypeResolver
	{
		public static Type? Resolve(string name)
		{
			try
			{
				return Type.GetType(name, ResolveAssembly, ResolveType, false);
			}
			catch (Exception ex) when (ex is ArgumentException or TypeLoadException or FileLoadException or BadImageFormatException)
			{
				return null;
			}
		}

		static Assembly? ResolveAssembly(AssemblyName name)
		{
			if (name.Name == null)
				return null;

			if (RemoteQueryPolicy.IsCoreLibraryName(name.Name))
				return typeof(object).Assembly;

			foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
				if (string.Equals(assembly.GetName().Name, name.Name, StringComparison.OrdinalIgnoreCase))
					return assembly;

			return null;
		}

		static Type? ResolveType(Assembly? assembly, string name, bool ignoreCase)
		{
			if (assembly != null)
				return assembly.GetType(name, false, ignoreCase);

			foreach (var candidate in AppDomain.CurrentDomain.GetAssemblies())
			{
				try
				{
					if (candidate.GetType(name, false, ignoreCase) is { } type)
						return type;
				}
				catch (Exception ex) when (ex is FileNotFoundException or FileLoadException or BadImageFormatException)
				{
					// a type of the assembly needs a dependency the client does not have
				}
			}

			return null;
		}
	}
}
