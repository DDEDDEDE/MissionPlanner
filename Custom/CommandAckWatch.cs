using System;
using log4net;

namespace MissionPlanner.CustomGcs
{
    /// <summary>
    /// E5: tracks the FC's COMMAND_ACK for one fire-and-forget command so a button can blink until the
    /// vehicle answers (user decision: Script blink stops on ACK).
    /// <list type="bullet">
    /// <item>ACCEPTED → <see cref="Phase.Idle"/> (normal colour).</item>
    /// <item>IN_PROGRESS → keeps <see cref="Phase.Waiting"/> until the final ACK.</item>
    /// <item>any other result, or no answer within <see cref="Timeout"/> → <see cref="Phase.Failed"/> for
    ///   <see cref="FailHold"/> (short red), reported via <c>cs.messageHigh</c>.</item>
    /// <item>link lost → <see cref="Cancel"/> → Idle.</item>
    /// </list>
    /// The ACK is matched on command id + the target sysid/compid (the ACK's source).
    /// The packet callback runs on the MAVLink reader thread; <see cref="Poll"/> runs on the UI timer.
    /// </summary>
    public class CommandAckWatch
    {
        static readonly ILog log = LogManager.GetLogger(typeof(CommandAckWatch));

        public enum Phase { Idle, Waiting, Failed }

        public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(10);
        public TimeSpan FailHold { get; set; } = TimeSpan.FromSeconds(2);

        readonly string _name;
        MAVLinkInterface _port;
        int _sub = -1;
        ushort _cmd;
        DateTime _deadline, _failUntil;
        volatile int _result = -1; // last MAV_RESULT, -1 = none yet
        Phase _phase = Phase.Idle;

        /// <param name="name">Shown in messages, e.g. "Script".</param>
        public CommandAckWatch(string name) => _name = name;

        public Phase Current => _phase;

        /// <summary>Last result text, e.g. "ACCEPTED", "DENIED", "응답 없음".</summary>
        public string LastResult { get; private set; } = "";

        /// <summary>Call before sending the command so a fast ACK cannot be missed.</summary>
        public void Start(MAVLinkInterface port, byte sysid, byte compid, MAVLink.MAV_CMD cmd)
        {
            Unsubscribe();
            _port = port;
            _cmd = (ushort)cmd;
            _result = -1;
            _deadline = DateTime.Now + Timeout;
            _phase = Phase.Waiting;
            _sub = port.SubscribeToPacketType(MAVLink.MAVLINK_MSG_ID.COMMAND_ACK, OnAck, sysid, compid);
        }

        bool OnAck(MAVLink.MAVLinkMessage msg)
        {
            try
            {
                var ack = msg.ToStructure<MAVLink.mavlink_command_ack_t>();
                if (ack.command == _cmd)
                {
                    _result = ack.result;
                    if (ack.result == (byte)MAVLink.MAV_RESULT.IN_PROGRESS)
                        _deadline = DateTime.Now + Timeout; // still alive: wait for the final ACK
                }
            }
            catch (Exception ex)
            {
                log.Debug(ex);
            }
            return true;
        }

        /// <summary>Advance the state; call from the UI tick. Returns the phase to draw.</summary>
        public Phase Poll(bool connected)
        {
            if (!connected && _phase != Phase.Idle)
            {
                Cancel();
                return _phase;
            }

            switch (_phase)
            {
                case Phase.Waiting:
                    var r = _result;
                    if (r == (byte)MAVLink.MAV_RESULT.ACCEPTED)
                        Finish(Phase.Idle, "ACCEPTED");
                    else if (r >= 0 && r != (byte)MAVLink.MAV_RESULT.IN_PROGRESS)
                        Finish(Phase.Failed, Enum.IsDefined(typeof(MAVLink.MAV_RESULT), (byte)r)
                            ? ((MAVLink.MAV_RESULT)r).ToString() : "RESULT " + r);
                    else if (DateTime.Now > _deadline)
                        Finish(Phase.Failed, "응답 없음");
                    break;
                case Phase.Failed:
                    if (DateTime.Now > _failUntil) _phase = Phase.Idle;
                    break;
            }
            return _phase;
        }

        public void Cancel()
        {
            Unsubscribe();
            _phase = Phase.Idle;
        }

        void Finish(Phase phase, string text)
        {
            Unsubscribe();
            LastResult = text;
            _phase = phase;
            log.Info(_name + " COMMAND_ACK: " + text);
            if (phase == Phase.Failed)
            {
                _failUntil = DateTime.Now + FailHold;
                try { MainV2.comPort.MAV.cs.messageHigh = _name + " 실패: " + text; } catch { }
            }
        }

        void Unsubscribe()
        {
            if (_sub != -1 && _port != null)
                _port.UnSubscribeToPacketType(_sub);
            _sub = -1;
        }
    }
}
