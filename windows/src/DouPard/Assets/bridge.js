/* 斗豹划词 · Doubao 同源协议桥 (Windows / WebView2 版)
 * 与 macOS 版 bridgeHelperScript 行为一致，仅把 WKWebView 的
 * window.webkit.messageHandlers.doubaoStream 换成 WebView2 的
 * window.chrome.webview.postMessage。
 */
(() => {
  if (window.__DBNativeBridgeInstalled) return true;
  window.__DBNativeBridgeInstalled = true;
  window.__DBStreamControllers = {};

  function getCookie(name) {
    const parts = (document.cookie || '').split(';');
    for (const p of parts) {
      const idx = p.indexOf('=');
      if (idx > 0 && p.slice(0, idx).trim() === name) {
        return decodeURIComponent(p.slice(idx + 1).trim());
      }
    }
    return '';
  }

  window.__DBGetCSRF = () => getCookie('passport_csrf_token') || getCookie('passport_csrf_token_default') || '';

  window.__DBFetchJSON = async (url, method, bodyObj, extraHeaders) => {
    const headers = Object.assign({
      'Accept': 'application/json, text/plain, */*'
    }, extraHeaders || {});
    const csrf = window.__DBGetCSRF();
    if (csrf && url.includes('/passport/')) {
      headers['x-tt-passport-csrf-token'] = csrf;
    }
    const opts = {
      method: method || 'GET',
      credentials: 'include',
      headers
    };
    if (bodyObj !== null && bodyObj !== undefined && method !== 'GET') {
      headers['Content-Type'] = headers['Content-Type'] || 'application/json';
      opts.body = typeof bodyObj === 'string' ? bodyObj : JSON.stringify(bodyObj);
    }
    const resp = await fetch(url, opts);
    const text = await resp.text();
    try {
      return { status: resp.status, json: JSON.parse(text), raw: text };
    } catch (_) {
      return { status: resp.status, json: null, raw: text };
    }
  };

  window.__DBFetchJSONStr = async (url, method, bodyJsonStr, headersJsonStr) => {
    try {
      const bodyObj = bodyJsonStr ? JSON.parse(bodyJsonStr) : null;
      const extraHeaders = headersJsonStr ? JSON.parse(headersJsonStr) : {};
      const r = await window.__DBFetchJSON(url, method, bodyObj, extraHeaders);
      return JSON.stringify(r);
    } catch (e) {
      return JSON.stringify({ status: 0, json: null, error: String((e && e.message) || e) });
    }
  };

  window.__DBAbortStream = (reqId) => {
    const ctrl = window.__DBStreamControllers[reqId];
    if (ctrl) {
      try { ctrl.abort(); } catch (_) {}
      delete window.__DBStreamControllers[reqId];
    }
  };

  function postMsg(payload) {
    try {
      window.chrome.webview.postMessage(payload);
    } catch (_) {}
  }

  function extractTextFromEventData(eventType, rawData) {
    if (!rawData) return { delta: '', replaceAll: false, meta: null, err: null, fin: false };
    let obj = rawData;
    if (typeof obj === 'string') {
      try { obj = JSON.parse(obj); } catch (_) { return { delta: '', replaceAll: false, meta: null, err: null, fin: false }; }
    }

    if (eventType === 2003) {
      return { delta: '', replaceAll: false, meta: null, err: null, fin: true };
    }
    if (eventType === 2005) {
      const msg = (obj.error_detail && obj.error_detail.message) || obj.message || obj.msg || '豆包服务返回错误';
      const code = (obj.error_detail && obj.error_detail.code) || obj.code || -1;
      return { delta: '', replaceAll: false, meta: null, err: { code, message: String(msg) }, fin: false };
    }

    let meta = null;
    if (obj.conversation_id || obj.section_id || obj.message_id) {
      meta = {
        conversation_id: obj.conversation_id ? String(obj.conversation_id) : null,
        section_id: obj.section_id ? String(obj.section_id) : null,
        message_id: obj.message_id ? String(obj.message_id) : null
      };
    }

    // 1. 兼容 event_type === 2001 (CMPL) 标准消息包
    if (obj.message && typeof obj.message.content === 'string') {
      const ct = obj.message.content_type;
      // 仅提取主回答文本（跳过推荐问题 2002、搜索卡片 2007 等）
      if (ct === undefined || ct === 2001 || ct === 2008 || ct === 2011 || ct === 1 || ct === 10000) {
        try {
          const inner = JSON.parse(obj.message.content);
          if (typeof inner.text === 'string' && inner.text.length > 0) {
            return { delta: inner.text, replaceAll: false, meta, err: null, fin: !!obj.is_finish };
          }
          if (inner.text_block && typeof inner.text_block.text === 'string') {
            return { delta: inner.text_block.text, replaceAll: false, meta, err: null, fin: !!obj.is_finish };
          }
        } catch (_) {
          if (obj.message.content.length > 0 && !obj.message.content.startsWith('{')) {
            return { delta: obj.message.content, replaceAll: false, meta, err: null, fin: !!obj.is_finish };
          }
        }
      }
    }

    // 2. 兼容 event_type === 2022 (BLOCKLIST) 或 patch_op
    if (Array.isArray(obj.blocks)) {
      let piece = '';
      for (const b of obj.blocks) {
        if (!b) continue;
        let c = b.content;
        if (typeof c === 'string') {
          try { c = JSON.parse(c); } catch (_) {}
        }
        if (c && typeof c.text === 'string') piece += c.text;
        else if (c && c.text_block && typeof c.text_block.text === 'string') piece += c.text_block.text;
      }
      if (piece) {
        return { delta: piece, replaceAll: false, meta, err: null, fin: false };
      }
    }

    if (Array.isArray(obj.patch_op)) {
      let piece = '';
      for (const op of obj.patch_op) {
        const pv = op && op.patch_value;
        if (!pv) continue;
        if (Array.isArray(pv.content_block)) {
          for (const blk of pv.content_block) {
            if (blk && blk.content && blk.content.text_block && typeof blk.content.text_block.text === 'string') {
              piece += blk.content.text_block.text;
            }
          }
        }
      }
      if (piece) {
        return { delta: piece, replaceAll: false, meta, err: null, fin: false };
      }
    }

    return { delta: '', replaceAll: false, meta, err: null, fin: !!obj.is_finish };
  }

  window.__DBStartStream = async (reqId, promptText, conversationId, sectionId) => {
    window.__DBAbortStream(reqId);
    const ctrl = new AbortController();
    window.__DBStreamControllers[reqId] = ctrl;

    try {
      const localMsgId = (crypto && crypto.randomUUID) ? crypto.randomUUID() : ('lm_' + Date.now() + '_' + Math.random().toString(16).slice(2));
      const hasConv = !!(conversationId && conversationId !== '0');
      const localConvId = hasConv ? conversationId : ('local_' + Date.now() + Math.floor(Math.random() * 10000));

      const params = new URLSearchParams({
        aid: '497858',
        device_platform: 'web',
        language: 'zh',
        pkg_type: 'release_version',
        real_aid: '497858',
        region: 'CN',
        samantha_web: '1',
        sys_region: 'CN',
        'use-olympus-account': '1',
        version_code: '20800'
      });

      const body = {
        messages: [
          {
            content: JSON.stringify({ text: promptText }),
            content_type: 2001,
            attachments: [],
            references: []
          }
        ],
        completion_option: {
          is_regen: false,
          with_suggest: false,
          need_create_conversation: !hasConv,
          launch_stage: 1,
          is_replace: false,
          is_delete: false,
          message_from: 0,
          event_id: '0'
        },
        conversation_id: hasConv ? conversationId : '0',
        local_conversation_id: localConvId,
        local_message_id: localMsgId
      };
      if (hasConv && sectionId && sectionId !== '0') {
        body.section_id = sectionId;
      }

      const resp = await fetch('https://www.doubao.com/samantha/chat/completion?' + params.toString(), {
        method: 'POST',
        credentials: 'include',
        signal: ctrl.signal,
        headers: {
          'Content-Type': 'application/json',
          'Accept': 'text/event-stream',
          'Agw-Js-Conv': 'str'
        },
        body: JSON.stringify(body)
      });

      const ctype = (resp.headers.get('content-type') || '').toLowerCase();
      if (!resp.ok || ctype.includes('application/json')) {
        const txt = await resp.text();
        let code = resp.status;
        let msg = txt.slice(0, 200);
        try {
          const j = JSON.parse(txt);
          code = j.code || (j.error && j.error.code) || code;
          msg = j.msg || j.message || (j.error && j.error.message) || msg;
        } catch (_) {}
        postMsg({ type: 'error', reqId, code, message: String(msg) });
        delete window.__DBStreamControllers[reqId];
        return;
      }

      const reader = resp.body.getReader();
      const decoder = new TextDecoder('utf-8');
      let buffer = '';
      let gotAnyText = false;

      while (true) {
        const { value, done } = await reader.read();
        if (done) break;
        buffer += decoder.decode(value, { stream: true });
        const lines = buffer.split(/\r?\n/);
        buffer = lines.pop() || '';

        for (const rawLine of lines) {
          const line = rawLine.trim();
          if (!line.startsWith('data:')) continue;
          const payloadStr = line.slice(5).trim();
          if (!payloadStr || payloadStr === '[DONE]') continue;

          try {
            const frame = JSON.parse(payloadStr);
            const et = frame.event_type;
            const ed = frame.event_data;
            const parsed = extractTextFromEventData(et, ed);
            if (parsed.meta) {
              postMsg({
                type: 'meta',
                reqId,
                conversationId: parsed.meta.conversation_id || '',
                sectionId: parsed.meta.section_id || '',
                messageId: parsed.meta.message_id || ''
              });
            }
            if (parsed.err) {
              postMsg({ type: 'error', reqId, code: parsed.err.code, message: parsed.err.message });
              delete window.__DBStreamControllers[reqId];
              return;
            }
            if (parsed.delta) {
              gotAnyText = true;
              postMsg({ type: 'delta', reqId, text: parsed.delta });
            }
            if (parsed.fin && et === 2003) {
              postMsg({ type: 'done', reqId });
              delete window.__DBStreamControllers[reqId];
              return;
            }
          } catch (_) {}
        }
      }

      if (!gotAnyText) {
        postMsg({ type: 'error', reqId, code: -2, message: '未收到回复内容，请检查豆包登录状态后重试' });
      } else {
        postMsg({ type: 'done', reqId });
      }
    } catch (e) {
      if (e && e.name === 'AbortError') return;
      postMsg({ type: 'error', reqId, code: -1, message: String((e && e.message) || e) });
    } finally {
      delete window.__DBStreamControllers[reqId];
    }
  };

  // ── 原版豆包神经网络语音朗读 (wss://ws-samantha.doubao.com/samantha/audio/tts) ──
  window.__DBTTSMap = window.__DBTTSMap || {};

  function uint8ToBase64(bytes) {
    let binary = '';
    const chunk = 0x8000;
    for (let i = 0; i < bytes.length; i += chunk) {
      binary += String.fromCharCode.apply(null, bytes.subarray(i, i + chunk));
    }
    return btoa(binary);
  }

  window.__DBStopTTS = (reqId) => {
    const ws = window.__DBTTSMap[reqId];
    if (ws) {
      try { ws.close(); } catch (_) {}
      delete window.__DBTTSMap[reqId];
    }
  };

  window.__DBStartTTS = (reqId, text, speakerId) => {
    window.__DBStopTTS(reqId);
    const cleanText = String(text || '').trim();
    if (!cleanText) {
      postMsg({ type: 'tts_error', reqId, message: '空文本' });
      return;
    }
    const params = new URLSearchParams({
      speaker: speakerId || 'zh_female_taozi_conversation_v4_wvae_bigtts',
      format: 'aac',
      speech_rate: '0',
      pitch: '0',
      aid: '497858',
      device_platform: 'web',
      language: 'zh',
      version_code: '20800',
      samantha_web: '1',
      'use-olympus-account': '1',
      region: 'CN',
      sys_region: 'CN'
    });
    const wsUrl = 'wss://ws-samantha.doubao.com/samantha/audio/tts?' + params.toString();
    let ws;
    try {
      ws = new WebSocket(wsUrl);
    } catch (e) {
      postMsg({ type: 'tts_error', reqId, message: String((e && e.message) || e) });
      return;
    }
    ws.binaryType = 'arraybuffer';
    window.__DBTTSMap[reqId] = ws;

    let sentenceChunks = [];
    let sentAny = false;
    let finished = false;

    function flushSentence() {
      if (!sentenceChunks.length) return;
      let total = 0;
      for (const c of sentenceChunks) total += c.length;
      const merged = new Uint8Array(total);
      let off = 0;
      for (const c of sentenceChunks) {
        merged.set(c, off);
        off += c.length;
      }
      sentenceChunks = [];
      if (merged.length > 0) {
        sentAny = true;
        postMsg({ type: 'tts_chunk', reqId, base64: uint8ToBase64(merged) });
      }
    }

    ws.onopen = () => {
      try {
        ws.send(JSON.stringify({ event: 'text', text: cleanText }));
        ws.send(JSON.stringify({ event: 'finish' }));
      } catch (e) {
        if (!finished) {
          finished = true;
          postMsg({ type: 'tts_error', reqId, message: String((e && e.message) || e) });
        }
      }
    };

    ws.onmessage = (ev) => {
      if (finished) return;
      if (typeof ev.data === 'string') {
        try {
          const obj = JSON.parse(ev.data);
          if (obj.event === 'sentence_end') {
            flushSentence();
          } else if (obj.event === 'finish') {
            flushSentence();
            finished = true;
            delete window.__DBTTSMap[reqId];
            try { ws.close(); } catch (_) {}
            postMsg({ type: 'tts_done', reqId });
          } else if (obj.code && obj.code !== 0 && obj.message) {
            finished = true;
            delete window.__DBTTSMap[reqId];
            try { ws.close(); } catch (_) {}
            postMsg({ type: 'tts_error', reqId, message: String(obj.message) });
          }
        } catch (_) {}
      } else if (ev.data instanceof ArrayBuffer) {
        sentenceChunks.push(new Uint8Array(ev.data));
      }
    };

    ws.onerror = () => {
      if (!finished) {
        finished = true;
        delete window.__DBTTSMap[reqId];
        postMsg({ type: 'tts_error', reqId, message: '豆包语音连接失败' });
      }
    };

    ws.onclose = () => {
      delete window.__DBTTSMap[reqId];
      if (!finished) {
        flushSentence();
        finished = true;
        if (sentAny) {
          postMsg({ type: 'tts_done', reqId });
        } else {
          postMsg({ type: 'tts_error', reqId, message: '语音连接提前关闭' });
        }
      }
    };
  };

  return true;
})();
