class XRIntervals:
    """Bounded 0.1ms upper bins. No per-frame history or input authority."""
    def __init__(self):
        self.bins={}
        self.count=0
        self.maximum=0

    def add(self,ns):
        if ns<0:return
        slot=min(10001,(ns+99999)//100000)
        self.bins[slot]=self.bins.get(slot,0)+1
        self.count+=1
        self.maximum=max(self.maximum,ns)

    def summary(self):
        if not self.count:return None
        result=[]
        seen=0
        for slot,n in sorted(self.bins.items()):
            seen+=n
            while len(result)<3 and 100*seen>=self.count*(50,95,99)[len(result)]:
                result.append(slot/10 if slot<=10000 else '>1000')
        return self.count,*result,round(self.maximum/1e6,4)


def recent_draw_ages(watch,loss):
    # Receipt of loss is an upper bound, not the instant the Player lost its texture.
    if not loss: return ()
    slot,end=loss
    return tuple((round((end-c)/1e6,2),round((end-d)/1e6,2))
                 for i,c,d in getattr(watch,'recent_draws',()) if i==slot and 0<c<=d<=end)


def xr_terminal_evidence(trace,*,failed):
    """Classify the receiver teardown only. Never infer hand or app state."""
    if '異常終了応答' in trace or '17受信' in trace or '監視停止通知' in trace:return '受信器異常・再送禁止'
    if '終了件数一致・失効後' in trace:return '失効後に件数のみ一致・正常終了未確認・再送禁止'
    if '本人終了による取消' in trace and failed:return '本人終了による失効・受信器の正常終了未確認・再送禁止'
    if failed:return '受信器異常・再送禁止'
    start=trace.get('許可受信')
    if start is None:return '入力許可未確認'
    counts=trace.get('終了件数一致')
    retired=trace.get('入力失効')
    notice=[(trace[name],name) for name in ('期限通知','照合中期限通知','停止通知','解除通知') if name in trace]
    if not notice or counts is None or retired is None:return '終了証拠不足'
    if any(type(v) is not int or v<=0 for v in (start,counts,retired,*(v for v,_ in notice))):
        return '終了時刻不明'
    first,kind=min(notice)
    if not start<=first<=max(v for v,_ in notice)<=counts:return '終了順序不一致'
    if retired<counts:return '入力失効が件数確認より先'
    return kind+'・件数照合後に失効'
