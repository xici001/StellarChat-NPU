# Minimal stdio MCP demo. No network, file access, expression evaluation or external modules.
$ErrorActionPreference = 'Stop'
[Console]::InputEncoding = [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
while ($null -ne ($line = [Console]::ReadLine())) {
    $rpc = ConvertFrom-Json -InputObject $line
    if ($null -eq $rpc.id) { continue }
    $reply = @{ jsonrpc="2.0"; id=$rpc.id }
    switch ($rpc.method) {
        'initialize' {
            $reply.result = @{ protocolVersion=$rpc.params.protocolVersion; serverInfo=@{name="local-clock";version="1.0.0"}; capabilities=@{tools=@{}} }
        }
        'ping' { $reply.result = @{} }
        'tools/list' {
            $reply.result = @{ tools=@(@{ name="now"; description="Read the local time"; inputSchema=@{type="object";properties=@{}} }) }
        }
        'tools/call' {
            if ($rpc.params.name -eq "now") {
                $reply.result = @{ content=@(@{type="text";text=("Local time " + (Get-Date -Format "yyyy-MM-dd HH:mm:ss zzz"))}) }
            } else { $reply.error=@{code=-32602;message="Unknown tool"} }
        }
        default { $reply.error=@{code=-32601;message="Unknown method"} }
    }
    [Console]::WriteLine(($reply | ConvertTo-Json -Compress -Depth 16))
    [Console]::Out.Flush()
}
