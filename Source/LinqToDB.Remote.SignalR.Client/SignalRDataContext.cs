using System;
using System.Threading.Tasks;

using Microsoft.AspNetCore.SignalR.Client;

namespace LinqToDB.Remote.SignalR
{
	/// <summary>
	/// Remote data context implementation over Signal/R.
	/// </summary>
	public class SignalRDataContext : RemoteDataContextBase
	{
		readonly SignalRLinqServiceClient _client;
		readonly HubConnection?           _ownedHubConnection;

		#region Init

		static readonly DataOptions _defaultDataOptions = new();

		/// <summary>
		/// Creates instance of http-based remote data context.
		/// </summary>
		/// <param name="client"></param>
		/// <param name="optionBuilder"></param>
		public SignalRDataContext(SignalRLinqServiceClient client, Func<DataOptions,DataOptions>? optionBuilder = null)
			: base(optionBuilder == null ? _defaultDataOptions : optionBuilder(_defaultDataOptions))
		{
			_client = client;
		}

		/// <summary>
		/// Creates instance of Signal/R-based remote data context over a hub connection the caller owns.
		/// The context never stops or disposes <paramref name="hubConnection"/>, so one connection can serve
		/// any number of contexts.
		/// </summary>
		/// <param name="hubConnection">Hub connection to use. The caller starts it and disposes it.</param>
		/// <param name="optionBuilder">Optional data options configuration callback.</param>
		public SignalRDataContext(HubConnection hubConnection, Func<DataOptions,DataOptions>? optionBuilder = null)
			: this(hubConnection, disposeHubConnection: false, optionBuilder)
		{
		}

		/// <summary>
		/// Creates instance of Signal/R-based remote data context over a hub connection.
		/// </summary>
		/// <param name="hubConnection">Hub connection to use.</param>
		/// <param name="disposeHubConnection">
		/// When <see langword="true"/>, the context takes ownership of <paramref name="hubConnection"/> and disposes
		/// it when the context is disposed. When <see langword="false"/>, the caller keeps ownership.
		/// </param>
		/// <param name="optionBuilder">Optional data options configuration callback.</param>
		public SignalRDataContext(HubConnection hubConnection, bool disposeHubConnection, Func<DataOptions,DataOptions>? optionBuilder = null)
			: this(new SignalRLinqServiceClient(hubConnection), optionBuilder)
		{
			if (disposeHubConnection)
				_ownedHubConnection = hubConnection;
		}

		#endregion

		#region Overrides

		protected override bool OwnsClient => false;

		protected override ILinqService GetClient()
		{
			return _client;
		}

		protected override string ContextIDPrefix => "SignalRRemoteLinqService";

		public override void Dispose()
		{
			base.Dispose();

			if (_ownedHubConnection != null)
				Task.Run(DisposeOwnedHubConnectionAsync).GetAwaiter().GetResult();
		}

		// HubConnection offers no synchronous disposal, and Task.Run keeps the wait off the caller's
		// synchronization context. A method rather than a lambda because DisposeAsync returns Task on
		// NETFX/netstandard2.0 and ValueTask on modern .NET, so a lambda is reducible on the former only
		// (IDE0200) while being required on the latter. That same split makes MA0215 fire on the former
		// only: returning the task directly compiles there and does not on the latter.
#pragma warning disable MA0215 // Return the task instead of awaiting it
		async Task DisposeOwnedHubConnectionAsync() => await _ownedHubConnection!.DisposeAsync().ConfigureAwait(false);
#pragma warning restore MA0215

		public override async ValueTask DisposeAsync()
		{
			await base.DisposeAsync().ConfigureAwait(false);

			if (_ownedHubConnection != null)
				await _ownedHubConnection.DisposeAsync().ConfigureAwait(false);
		}

		#endregion
	}
}
