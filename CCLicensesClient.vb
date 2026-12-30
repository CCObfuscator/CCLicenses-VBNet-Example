Imports System.Net.Http.Headers
Imports System.Net.Security
Imports System.Security.Cryptography
Imports System.Security.Cryptography.X509Certificates
Imports System.Text
Imports System.Text.Json.Nodes
Imports Org.BouncyCastle.Crypto.Parameters
Imports Org.BouncyCastle.Crypto.Signers
Imports Org.BouncyCastle.Security

''' <summary>The server answered, and the answer is no: wrong key, expired, banned, other computer...</summary>
Public NotInheritable Class LicenseException
    Inherits Exception
    Public Sub New(message As String)
        MyBase.New(message)
    End Sub
End Class

''' <summary>The answer cannot be trusted. Treat it as an attack, never as a network problem.</summary>
Public NotInheritable Class UntrustedServerException
    Inherits Exception
    Public Sub New(message As String)
        MyBase.New(message)
    End Sub
End Class

''' <summary>
''' Client for the CCLicenses API v1. Each session creates its own Ed25519 key pair and signs
''' every request; every answer must be signed with the key of your application.
''' </summary>
Public NotInheritable Class CCLicensesClient
    Implements IDisposable

    Private ReadOnly _http As HttpClient
    Private ReadOnly _oneAtATime As New SemaphoreSlim(1, 1) ' each request uses the nonce of the previous answer
    Private ReadOnly _apiUrl As String
    Private ReadOnly _appName As String
    Private ReadOnly _ownerId As String
    Private ReadOnly _serverKey As Ed25519PublicKeyParameters
    Private _sessionKey As Ed25519PrivateKeyParameters
    Private _sessionPublicKey As String = ""
    Private _sessionId As String = ""
    Private _nonce As String = ""
    Private _counter As Long
    Private _pinMismatch As Boolean

    Public Sub New(apiUrl As String, appName As String, ownerId As String, publicKeyHex As String, Optional tlsPins As String() = Nothing)
        Dim address As New Uri(apiUrl)
        If address.Scheme <> Uri.UriSchemeHttps AndAlso Not address.IsLoopback Then Throw New ArgumentException("The API address must use https.")
        If publicKeyHex.Length <> 64 Then Throw New ArgumentException("Set the 64-character public key of your application.")
        _apiUrl = apiUrl
        _appName = appName
        _ownerId = ownerId
        _serverKey = New Ed25519PublicKeyParameters(Convert.FromHexString(publicKeyHex))

        Dim handler As New HttpClientHandler With {.AllowAutoRedirect = False}
        If tlsPins IsNot Nothing AndAlso tlsPins.Length > 0 Then
            handler.ServerCertificateCustomValidationCallback =
                Function(request, certificate, chain, errors)
                    If errors <> SslPolicyErrors.None OrElse chain Is Nothing Then Return False
                    _pinMismatch = Not chain.ChainElements.Any(Function(element) tlsPins.Contains(PinOf(element.Certificate)))
                    Return Not _pinMismatch
                End Function
        End If
        _http = New HttpClient(handler) With {.Timeout = TimeSpan.FromSeconds(15)}
        _http.DefaultRequestHeaders.UserAgent.Add(New ProductInfoHeaderValue("CCLicenses-VBNet", "1.0"))
    End Sub

    ''' <summary>Opens a session. It does not grant access by itself: sign in afterwards.</summary>
    Public Async Function HelloAsync(version As String, Optional programHash As String = "") As Task
        Await _oneAtATime.WaitAsync()
        Try
            _sessionKey = New Ed25519PrivateKeyParameters(New SecureRandom())
            _sessionPublicKey = Hex(_sessionKey.GeneratePublicKey().GetEncoded())
            _counter = 0
            Dim data = Await PostAsync(New Dictionary(Of String, String) From {{"type", "hello"}, {"cver", version}, {"chash", programHash}})
            _sessionId = Text(data, "sid")
        Finally
            _oneAtATime.Release()
        End Try
    End Function

    ''' <summary>Signs in with a license key. The first time, the key is activated for this computer.</summary>
    Public Function LicenseAsync(key As String, hwid As String) As Task(Of JsonObject)
        Return CallAsync("license", New Dictionary(Of String, String) From {{"key", key}, {"hwid", hwid}})
    End Function

    ''' <summary>Creates a user with a password, using a key nobody has used.</summary>
    Public Function RegisterAsync(username As String, password As String, key As String, hwid As String) As Task(Of JsonObject)
        Return CallAsync("register", New Dictionary(Of String, String) From {{"username", username}, {"pass", password}, {"key", key}, {"hwid", hwid}})
    End Function

    Public Function LoginAsync(username As String, password As String, hwid As String, Optional twoFactorCode As String = "") As Task(Of JsonObject)
        Return CallAsync("login", New Dictionary(Of String, String) From {{"username", username}, {"pass", password}, {"hwid", hwid}, {"code", twoFactorCode}})
    End Function

    ''' <summary>Asks again if the license is still valid.</summary>
    Public Function CheckAsync() As Task(Of JsonObject)
        Return CallAsync("check")
    End Function

    ''' <summary>Counts this computer against "Devices per user".</summary>
    Public Function RegisterDeviceAsync() As Task(Of JsonObject)
        Return CallAsync("device")
    End Function

    ''' <summary>Reads a value you created in console > Variables.</summary>
    Public Async Function GetVariableAsync(id As String) As Task(Of String)
        Return Text(Await CallAsync("var", New Dictionary(Of String, String) From {{"varid", id}}), "message")
    End Function

    ''' <summary>Downloads a file you added in console > Files. The link works once.</summary>
    Public Async Function DownloadFileAsync(id As String) As Task(Of Byte())
        Return Await _http.GetByteArrayAsync(Text(Await CallAsync("file", New Dictionary(Of String, String) From {{"fileid", id}}), "url"))
    End Function

    Public Function LogAsync(message As String) As Task(Of JsonObject)
        Return CallAsync("log", New Dictionary(Of String, String) From {{"message", message}})
    End Function

    Public Function LogoutAsync() As Task(Of JsonObject)
        Return CallAsync("logout")
    End Function

    Private Async Function CallAsync(type As String, Optional fields As Dictionary(Of String, String) = Nothing) As Task(Of JsonObject)
        Await _oneAtATime.WaitAsync()
        Try
            Return Await PostAsync(SignedRequest(type, If(fields, New Dictionary(Of String, String))))
        Finally
            _oneAtATime.Release()
        End Try
    End Function

    Private Function SignedRequest(type As String, fields As Dictionary(Of String, String)) As Dictionary(Of String, String)
        If _sessionId.Length = 0 Then Throw New InvalidOperationException("Call HelloAsync first.")
        Dim body = String.Join("&", fields.Select(Function(field) Uri.EscapeDataString(field.Key) & "=" & Uri.EscapeDataString(field.Value)))
        _counter += 1
        Dim counter = _counter.ToString()
        ' These six lines, in this order, are what the server verifies.
        Dim message = String.Join(vbLf, "CCL1", type, _sessionId, counter, _nonce, Hex(SHA256.HashData(Encoding.UTF8.GetBytes(body))))
        Return New Dictionary(Of String, String) From {{"type", type}, {"sid", _sessionId}, {"ctr", counter}, {"n", _nonce}, {"sig", Sign(message)}, {"p", body}}
    End Function

    Private Async Function PostAsync(form As Dictionary(Of String, String)) As Task(Of JsonObject)
        form("app") = _appName
        form("ownerid") = _ownerId
        form("cpub") = _sessionPublicKey
        Using response = Await SendAsync(form)
            Dim raw = Await response.Content.ReadAsByteArrayAsync()
            ' An unsigned 5xx comes from a proxy or a server that is down: a connection problem, not an answer.
            If response.StatusCode >= 500 AndAlso Not response.Headers.Contains("x-signature-ed25519") Then Throw New HttpRequestException($"The license server is not available ({CInt(response.StatusCode)}).")
            If Encoding.UTF8.GetString(raw) = "CC_INVALID_APP" Then Throw New LicenseException("Application not found. Check AppName and OwnerId.")

            ' Verify the exact bytes received, before reading anything from them.
            VerifySignature(response.Headers, raw)
            Dim data = JsonNode.Parse(raw).AsObject()
            If Text(data, "ownerid") <> _ownerId Then Throw New UntrustedServerException("The answer belongs to another application.")
            If Text(data, "n").Length > 0 Then _nonce = Text(data, "n")
            If Text(data, "success") <> "true" Then Throw New LicenseException(Text(data, "message"))
            Return data
        End Using
    End Function

    Private Async Function SendAsync(form As Dictionary(Of String, String)) As Task(Of HttpResponseMessage)
        Try
            Return Await _http.PostAsync(_apiUrl, New FormUrlEncodedContent(form))
        Catch ex As HttpRequestException When _pinMismatch
            Throw New UntrustedServerException("The certificate of the server does not match the pinned keys.")
        End Try
    End Function

    Private Sub VerifySignature(headers As HttpResponseHeaders, body As Byte())
        Dim values As IEnumerable(Of String) = Nothing
        Dim timestamp = If(headers.TryGetValues("x-signature-timestamp", values), values.First(), "")
        Dim signature = If(headers.TryGetValues("x-signature-ed25519", values), values.First(), "")
        Dim seconds As Long
        If Not Long.TryParse(timestamp, seconds) OrElse signature.Length <> 128 Then Throw New UntrustedServerException("The answer is not signed.")
        ' An old answer could have been recorded while the license was still valid.
        If Math.Abs(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - seconds) > 60 Then Throw New UntrustedServerException("The answer is too old. Check the date and time of this computer.")
        Dim signer As New Ed25519Signer()
        signer.Init(False, _serverKey)
        Dim stamp = Encoding.ASCII.GetBytes(timestamp)
        signer.BlockUpdate(stamp, 0, stamp.Length)
        signer.BlockUpdate(body, 0, body.Length)
        If Not signer.VerifySignature(Convert.FromHexString(signature)) Then Throw New UntrustedServerException("The signature of the answer is not valid.")
    End Sub

    Private Function Sign(message As String) As String
        Dim signer As New Ed25519Signer()
        signer.Init(True, _sessionKey)
        Dim bytes = Encoding.UTF8.GetBytes(message)
        signer.BlockUpdate(bytes, 0, bytes.Length)
        Return Hex(signer.GenerateSignature())
    End Function

    ''' <summary>Same value as: openssl x509 -pubkey | openssl pkey -pubin -outform der | openssl dgst -sha256 -binary | base64</summary>
    Public Shared Function PinOf(certificate As X509Certificate2) As String
        Return Convert.ToBase64String(SHA256.HashData(certificate.PublicKey.ExportSubjectPublicKeyInfo()))
    End Function

    Private Shared Function Hex(bytes As Byte()) As String
        Return Convert.ToHexString(bytes).ToLowerInvariant()
    End Function

    Private Shared Function Text(data As JsonObject, name As String) As String
        Return If(data(name)?.ToString(), "")
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        _http.Dispose()
    End Sub
End Class
