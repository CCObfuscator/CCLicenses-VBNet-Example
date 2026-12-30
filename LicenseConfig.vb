''' <summary>
''' Values of YOUR application: console > Applications > Integration.
'''
''' Keep them compiled into the program. In an editable file (json, ini...) anyone could
''' replace the address and the public key, and point the program to a fake server.
''' None of them is secret. Never add your seller key here.
''' </summary>
Friend Module LicenseConfig
    Public ReadOnly ApiUrl As String = "https://YOUR-LICENSES-HOST/api/v1/"
    Public ReadOnly AppName As String = "YOUR_APP_NAME"
    Public ReadOnly OwnerId As String = "YOUR_OWNER_ID"
    Public ReadOnly PublicKey As String = "YOUR_PUBLIC_KEY" ' 64 hex characters

    ''' <summary>Sent when connecting. "Minimum client build" in App settings can reject old versions.</summary>
    Public ReadOnly Version As String = "1.0.0"

    ''' <summary>
    ''' Optional TLS pins: base64 SHA-256 of a public key in the certificate chain. Leave it empty to
    ''' use normal certificate checks. If you use it, always add a second backup pin (see README).
    ''' </summary>
    Public ReadOnly TlsPins As String() = {}

    ''' <summary>How often the license is checked again. Must stay below 120 seconds.</summary>
    Public ReadOnly CheckEvery As TimeSpan = TimeSpan.FromSeconds(60)
End Module
