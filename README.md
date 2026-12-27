# PCShutdown

A program for computer power management (Shutdown, Reboot, Sleep mode, Hibernation, Screen Lock) via a local network.

`curl http://remote_pc_ip:8888?action={reboot|shutdown|lock|sleep|hibernate|cancel}&password=you_password&delay=delay_in_seconds`

for reboot pc via 15 seconds with ip 192.168.0.15 use next command:

`curl http://192.168.0.15:8888?action=reboot&password=you_password&delay=15`

There is also a mini interface available at `http://pc_ip_address:8888`

## HOMEd Custom auto-discovery

Enable MQTT and `MQTT.HOMEd.Discovery` in the application settings. On every MQTT connection PCShutdown publishes a retained device description to:

```
{Prefix}/custom[/{Instance}]/pcshutdown_{machine}_mqtt
```

The defaults are `Prefix: "homed"` and an empty `Instance` (the main HOMEd Custom instance). The service creates a device named `PCShutdown ({machine})` with volume, mute, playback, command and quick-action controls. Its availability follows the retained `pcshutdown/{machine}/status` topic (`online` / `offline`, including the MQTT Last Will).

The payload follows the [HOMEd Custom MQTT device format](https://wiki.homed.dev/custom/mqtt/) and does not publish direct Home Assistant discovery topics. The device is created with HOMEd's Home Assistant and cloud forwarding flags disabled; they can be enabled later in HOMEd Web.
