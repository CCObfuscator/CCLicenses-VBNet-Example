Imports System.Text.Json.Nodes

''' <summary>
''' Signs in and keeps checking while the program runs, so a ban, a pause or the end of the
''' license takes effect in about a minute and not at the next start.
''' </summary>
Public NotInheritable Class LicenseGuard
    Implements IDisposable

    Private Const AllowedNetworkFailures As Integer = 5
    Private ReadOnly _client As CCLicensesClient
    Private ReadOnly _key As String
    Private ReadOnly _hwid As String
    Private ReadOnly _version As String
    Private ReadOnly _programHash As String
    Private ReadOnly _stop As New CancellationTokenSource()

    ''' <summary>Called once, from a background thread, when the program must stop working.</summary>
    Public Event Lost(reason As String)

    Public Property ExpiresAt As DateTimeOffset

    Public Sub New(client As CCLicensesClient, key As String, hwid As String, version As String, programHash As String)
        _client = client
        _key = key
        _hwid = hwid
        _version = version
        _programHash = programHash
    End Sub

    ''' <summary>Throws if the license is not valid or the server cannot be reached. Do not start without it.</summary>
    Public Async Function StartAsync(checkEvery As TimeSpan) As Task
        Await SignInAsync()
        Dim watching = Task.Run(Function() WatchAsync(checkEvery))
    End Function

    Private Async Function SignInAsync() As Task
        Await _client.HelloAsync(_version, _programHash)
        ReadExpiry(Await _client.LicenseAsync(_key, _hwid))
        Await _client.RegisterDeviceAsync()
    End Function

    Private Async Function WatchAsync(checkEvery As TimeSpan) As Task
        Dim failures = 0
        While Not _stop.IsCancellationRequested
            Try
                Await Task.Delay(checkEvery, _stop.Token)
                Await CheckAgainAsync()
                failures = 0
            Catch ex As OperationCanceledException When _stop.IsCancellationRequested
                Return
            Catch ex As Exception
                failures += 1
                Dim isNetwork = TypeOf ex Is HttpRequestException OrElse TypeOf ex Is TaskCanceledException
                If Not isNetwork OrElse failures >= AllowedNetworkFailures Then
                    RaiseEvent Lost(ex.Message)
                    Return
                End If
            End Try
        End While
    End Function

    Private Async Function CheckAgainAsync() As Task
        Dim signInAgain = False
        Try
            ReadExpiry(Await _client.CheckAsync())
        Catch ex As Exception When TypeOf ex IsNot UntrustedServerException
            signInAgain = True
        End Try
        ' The session may just have ended. A new sign-in tells whether the license is still good.
        If signInAgain Then Await SignInAsync()
    End Function

    Private Sub ReadExpiry(data As JsonObject)
        ExpiresAt = data("info")("subscriptions").AsArray().Max(Function(item) DateTimeOffset.FromUnixTimeSeconds(Long.Parse(item("expiry").ToString())))
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        _stop.Cancel()
    End Sub
End Class
