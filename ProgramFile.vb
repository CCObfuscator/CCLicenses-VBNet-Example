Imports System.Reflection
Imports System.Security.Cryptography

Friend Module ProgramFile
    ''' <summary>
    ''' SHA-256 of the file that contains your code: the .exe when it is published as a single
    ''' file, or the .dll next to it otherwise.
    ''' </summary>
    Public Function Hash() As String
        Dim path = Assembly.GetExecutingAssembly().Location
        Using program = File.OpenRead(If(path.Length > 0, path, Environment.ProcessPath))
            Return Convert.ToHexString(SHA256.HashData(program)).ToLowerInvariant()
        End Using
    End Function
End Module
