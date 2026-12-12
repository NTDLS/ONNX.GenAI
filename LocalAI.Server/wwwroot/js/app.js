"use strict";

// Test chat page for the LocalAI OpenAI compatible API.
// Everything goes through the public endpoints: /v1/chat/completions, /v1/context/*, /api/* (prompts, models, tools, settings).

(() => {
    const SUMMARY_HEADER = "[Summary of the earlier conversation]";
    const $ = id => document.getElementById(id);

    const state = {
        models: [],            // [{ profile, info }]
        systemPrompts: [],
        compactionPrompts: [],
        settings: [],
        formats: { chat_formats: [], tool_formats: [] }, // registered by the model family libraries
        conversation: [],      // OpenAI messages without the system prompt (a compaction summary may be first)
        abort: null,
        busy: false,
        lastPromptTokens: null
    };

    // ---------------------------------------------------------------- API helpers

    async function api(method, url, body) {
        const response = await fetch(url, {
            method,
            headers: body !== undefined ? { "Content-Type": "application/json" } : undefined,
            body: body !== undefined ? JSON.stringify(body) : undefined
        });
        if (response.status === 204) return null;
        const text = await response.text();
        let data = null;
        try { data = text ? JSON.parse(text) : null; } catch { data = { error: { message: text } }; }
        if (!response.ok) throw new Error(data?.error?.message || `${response.status} ${response.statusText}`);
        return data;
    }

    // ---------------------------------------------------------------- Loading

    async function loadAll() {
        const [models, systemPrompts, compactionPrompts, settings, formats] = await Promise.all([
            api("GET", "/api/models"),
            api("GET", "/api/system-prompts"),
            api("GET", "/api/compaction-prompts"),
            api("GET", "/api/settings"),
            api("GET", "/api/formats")
        ]);
        state.models = models;
        state.systemPrompts = systemPrompts;
        state.compactionPrompts = compactionPrompts;
        state.settings = settings;
        state.formats = formats;
    }

    function currentModel() {
        return state.models.find(o => o.profile.id === $("model").value);
    }

    function fillModelSelect() {
        const select = $("model");
        const previous = select.value || localStorage.getItem("localai.model");
        select.innerHTML = "";
        for (const { profile, info } of state.models) {
            if (!profile.is_enabled) continue;
            const option = new Option(`${profile.display_name}${info.available ? "" : " (unavailable)"}`, profile.id);
            if (profile.description) option.title = profile.description;
            select.add(option);
        }
        if (previous && [...select.options].some(o => o.value === previous)) select.value = previous;
    }

    function fillPromptSelects() {
        const system = $("systemPromptSelect");
        const selectedSystem = system.value;
        system.innerHTML = "";
        system.add(new Option("(custom / none)", ""));
        for (const prompt of state.systemPrompts) system.add(new Option(prompt.name, prompt.id));
        if (selectedSystem) system.value = selectedSystem;

        const compaction = $("compactionPromptSelect");
        const selectedCompaction = compaction.value;
        compaction.innerHTML = "";
        compaction.add(new Option("(model default)", ""));
        for (const prompt of state.compactionPrompts) compaction.add(new Option(prompt.name, prompt.id));
        if (selectedCompaction) compaction.value = selectedCompaction;
    }

    // Applies the selected model's defaults (from the database) to the controls.
    function applyModelDefaults() {
        const model = currentModel();
        if (!model) return;
        const { profile, info } = model;
        localStorage.setItem("localai.model", profile.id);

        $("temperature").value = profile.temperature;
        $("topP").value = profile.top_p;
        $("topK").value = profile.top_k;
        $("repetitionPenalty").value = profile.repetition_penalty;
        $("maxTokens").value = profile.default_max_tokens;
        updateRangeLabels();

        $("systemPromptSelect").value = profile.system_prompt_id ?? "";
        onSystemPromptSelected();
        $("compactionPromptSelect").value = "";

        // Reasoning.
        const reasoning = info.reasoning;
        $("thinkingRow").classList.toggle("hidden", reasoning === "none");
        $("thinking").disabled = reasoning !== "toggle";
        $("thinking").checked = reasoning !== "none";
        $("thinkingNote").textContent =
            reasoning === "always" ? "This model always reasons before it answers." :
            reasoning === "toggle" ? "This model can think or answer directly." : "";

        // Tools.
        $("useTools").disabled = !info.supports_tools;
        if (!info.supports_tools) $("useTools").checked = false;
        $("toolsNote").textContent = info.supports_tools
            ? "read_file, write_file, list_files, find_files and grep run on the server. Relative paths start from the workspace folder above."
            : "This model was not trained to call tools.";

        renderModelMeta();
        updateContextMeter();
    }

    function renderModelMeta() {
        const model = currentModel();
        const meta = $("modelMeta");
        meta.innerHTML = "";
        if (!model) return;
        const { info } = model;
        const badges = [
            [info.available ? (info.loaded ? "loaded" : "ready") : "unavailable", info.available ? "ok" : "warn"],
            [`${info.context_length.toLocaleString()} ctx`, ""],
            [`reasoning: ${info.reasoning}`, ""],
            [info.supports_tools ? "tools" : "no tools", ""],
            ["json", ""]
        ];
        for (const [text, kind] of badges) {
            const span = document.createElement("span");
            span.className = `badge ${kind}`;
            span.textContent = text;
            meta.appendChild(span);
        }
        if (!info.available) {
            const note = document.createElement("div");
            note.className = "muted small";
            note.textContent = info.status;
            meta.appendChild(note);
        }
        $("chatTitle").textContent = `Chat · ${model.profile.display_name}`;
    }

    function onSystemPromptSelected() {
        const id = Number($("systemPromptSelect").value);
        const prompt = state.systemPrompts.find(o => o.id === id);
        $("systemPrompt").value = prompt ? prompt.content : "";
    }

    function updateRangeLabels() {
        $("temperatureValue").textContent = Number($("temperature").value).toFixed(2);
        $("topPValue").textContent = Number($("topP").value).toFixed(2);
    }

    // ---------------------------------------------------------------- Requests

    function systemMessage() {
        const text = $("systemPrompt").value.trim();
        return text ? [{ role: "system", content: text }] : [];
    }

    // Messages as sent to the API: reasoning is not sent back.
    function outgoingMessages() {
        return [
            ...systemMessage(),
            ...state.conversation.map(m => {
                const message = { role: m.role, content: m.content ?? null };
                if (m.tool_calls) message.tool_calls = m.tool_calls;
                if (m.tool_call_id) message.tool_call_id = m.tool_call_id;
                if (m.name) message.name = m.name;
                return message;
            })
        ];
    }

    function compactionOptions() {
        const promptId = $("compactionPromptSelect").value;
        return {
            enabled: $("autoCompact").checked,
            threshold: Number($("compactThreshold").value) || 0.75,
            keep_recent: Number($("keepRecent").value) || 4,
            max_summary_tokens: Number($("summaryTokens").value) || 512,
            prompt_id: promptId ? Number(promptId) : undefined
        };
    }

    function buildRequest() {
        const model = currentModel();
        const request = {
            model: model.profile.id,
            messages: outgoingMessages(),
            stream: $("stream").checked,
            stream_options: $("stream").checked ? { include_usage: true } : undefined,
            temperature: Number($("temperature").value),
            top_p: Number($("topP").value),
            top_k: Number($("topK").value),
            repetition_penalty: Number($("repetitionPenalty").value),
            max_tokens: Number($("maxTokens").value) || undefined,
            compaction: compactionOptions()
        };

        const seed = $("seed").value.trim();
        if (seed !== "") request.seed = Number(seed);

        const stop = $("stop").value.split("\n").map(o => o.replace(/\\n/g, "\n")).filter(o => o.length > 0);
        if (stop.length) request.stop = stop;

        if (model.info.reasoning === "toggle") request.enable_thinking = $("thinking").checked;

        const format = $("responseFormat").value;
        if (format === "json_object") request.response_format = { type: "json_object" };
        if (format === "json_schema") {
            let schema;
            try { schema = JSON.parse($("jsonSchema").value); }
            catch (e) { throw new Error(`The JSON schema is not valid JSON: ${e.message}`); }
            request.response_format = { type: "json_schema", json_schema: { name: "response", schema, strict: true } };
        }

        if ($("useTools").checked && model.info.supports_tools) {
            request.builtin_tools = true;
            request.tool_choice = $("toolChoice").value;
        }

        return request;
    }

    // Sends one request and renders the reply as it arrives. Returns the assistant message and finish reason.
    async function complete(view) {
        const request = buildRequest();
        state.abort = new AbortController();

        const response = await fetch("/v1/chat/completions", {
            method: "POST",
            headers: { "Content-Type": "application/json" },
            body: JSON.stringify(request),
            signal: state.abort.signal
        });

        if (!response.ok) {
            let message = `${response.status} ${response.statusText}`;
            try { message = (await response.json()).error.message; } catch { /* keep the status */ }
            throw new Error(message);
        }

        const message = { role: "assistant", content: "", reasoning_content: "", tool_calls: [] };
        let finishReason = null, usage = null, timings = null;

        if (!request.stream) {
            const data = await response.json();
            if (data.compaction) applyCompaction(data.compaction);
            const choice = data.choices[0];
            message.content = choice.message.content ?? "";
            message.reasoning_content = choice.message.reasoning_content ?? "";
            message.tool_calls = choice.message.tool_calls ?? [];
            finishReason = choice.finish_reason;
            usage = data.usage;
            timings = data.timings;
            view.update(message);
        } else {
            const reader = response.body.getReader();
            const decoder = new TextDecoder();
            let buffer = "";
            for (;;) {
                const { value, done } = await reader.read();
                if (done) break;
                buffer += decoder.decode(value, { stream: true });
                let index;
                while ((index = buffer.indexOf("\n\n")) >= 0) {
                    const event = buffer.slice(0, index);
                    buffer = buffer.slice(index + 2);
                    for (const line of event.split("\n")) {
                        if (!line.startsWith("data:")) continue;
                        const payload = line.slice(5).trim();
                        if (payload === "[DONE]") continue;
                        const chunk = JSON.parse(payload);
                        if (chunk.error) throw new Error(chunk.error.message);
                        if (chunk.compaction) applyCompaction(chunk.compaction, view);
                        if (chunk.usage) usage = chunk.usage;
                        if (chunk.timings) timings = chunk.timings;
                        const choice = chunk.choices?.[0];
                        if (!choice) continue;
                        const delta = choice.delta || {};
                        if (delta.reasoning_content) message.reasoning_content += delta.reasoning_content;
                        if (delta.content) message.content += delta.content;
                        if (delta.tool_calls) {
                            for (const call of delta.tool_calls) {
                                const existing = message.tool_calls[call.index ?? message.tool_calls.length];
                                if (existing) existing.function.arguments += call.function?.arguments ?? "";
                                else message.tool_calls.push({ id: call.id, type: call.type || "function", function: { ...call.function } });
                            }
                        }
                        if (choice.finish_reason) finishReason = choice.finish_reason;
                        view.update(message);
                    }
                }
            }
        }

        view.finish(message, finishReason, usage, timings);
        if (usage) {
            state.lastPromptTokens = usage.prompt_tokens + usage.completion_tokens;
            updateContextMeter();
        }

        const clean = { role: "assistant", content: message.content || (message.tool_calls.length ? null : "") };
        if (message.reasoning_content) clean.reasoning_content = message.reasoning_content;
        if (message.tool_calls.length) clean.tool_calls = message.tool_calls.map(({ id, type, function: f }) => ({ id, type, function: f }));
        return { message: clean, finishReason };
    }

    // The server compacted the conversation: adopt its version (without our own system prompt, which we send every time).
    function applyCompaction(info, view) {
        if (!info.applied) {
            if (info.note) addNotice(`Compaction: ${info.note}`);
            return;
        }
        const messages = info.messages.filter(m => !(m.role === "system" && !(m.content || "").startsWith(SUMMARY_HEADER)));
        state.conversation = messages;
        renderConversation();
        addNotice(`Context compacted: ${info.summarized_messages} messages summarized, ${info.tokens_before} → ${info.tokens_after} prompt tokens.` +
            (info.note ? `\n${info.note}` : ""));
        if (view) view.reattach();
    }

    async function send(text) {
        const model = currentModel();
        if (!model) return;
        if (!model.info.available) {
            addNotice(`The model is not available: ${model.info.status}`);
            return;
        }

        if (text) {
            state.conversation.push({ role: "user", content: text });
            renderMessage(state.conversation[state.conversation.length - 1]);
        }

        setBusy(true);
        try {
            const rounds = Math.max(1, Number($("maxToolRounds").value) || 5);
            for (let round = 0; round < rounds; round++) {
                const view = createAssistantView();
                const { message, finishReason } = await complete(view);
                state.conversation.push(message);

                if (finishReason !== "tool_calls" || !message.tool_calls?.length) break;
                if (!$("autoRunTools").checked) {
                    addNotice("The model asked to call tools; automatic running is off.");
                    break;
                }

                for (const call of message.tool_calls) {
                    setStatus(`Running ${call.function.name}…`);
                    const result = await api("POST", "/api/tools/execute", { name: call.function.name, arguments: call.function.arguments, workspace: $("workspace").value.trim() || null });
                    const toolMessage = { role: "tool", tool_call_id: call.id, name: call.function.name, content: result.content };
                    state.conversation.push(toolMessage);
                    renderMessage(toolMessage);
                }
                setStatus("Generating…");
                if (round === rounds - 1) addNotice(`Stopped after ${rounds} tool rounds.`);
            }
        } catch (error) {
            if (error.name === "AbortError") addNotice("Stopped.");
            else addError(error.message);
        } finally {
            setBusy(false);
            refreshModels();
        }
    }

    // ---------------------------------------------------------------- Rendering

    function messagesElement() { return $("messages"); }

    function scrollToBottom(force) {
        const element = messagesElement();
        const nearBottom = element.scrollHeight - element.scrollTop - element.clientHeight < 120;
        if (force || nearBottom) element.scrollTop = element.scrollHeight;
    }

    // ---------------------------------------------------------------- Markdown

    // Chat messages are rendered to HTML by the server with Markdig (markdown, emoji shortcodes and smileys);
    // raw HTML in a message is escaped there and unsafe links are removed, so the result can be inserted as is.
    const markdownCache = new Map(); // text -> Promise<html>

    function markdownHtml(texts) {
        const missing = [...new Set(texts.filter(t => t && !markdownCache.has(t)))];
        if (missing.length) {
            const request = api("POST", "/api/markdown", { texts: missing }).then(r => r.html);
            missing.forEach((t, i) => markdownCache.set(t, request.then(html => html[i])));
            request.catch(() => missing.forEach(t => markdownCache.delete(t)));
            while (markdownCache.size > 300) markdownCache.delete(markdownCache.keys().next().value);
        }
        return Promise.all(texts.map(t => t ? markdownCache.get(t) : ""));
    }

    // Shows text as markdown in an element. Updates while a reply streams are coalesced: one render at a time,
    // always of the latest text, and the plain text shows until the first render arrives.
    function markdownView(element) {
        let latest = "", shown = null, busy = false;
        element.classList.add("markdown");

        async function pump() {
            if (busy) return;
            busy = true;
            try {
                while (latest !== shown) {
                    const text = latest;
                    try {
                        const [html] = await markdownHtml([text]);
                        element.innerHTML = html;
                        for (const link of element.querySelectorAll("a")) {
                            if (link.getAttribute("href")) { link.target = "_blank"; link.rel = "noopener noreferrer"; }
                            else link.removeAttribute("href");
                        }
                    } catch {
                        element.textContent = text;
                    }
                    shown = text;
                }
            } finally {
                busy = false;
            }
        }

        return {
            set(text) {
                latest = text || "";
                if (shown === null) element.textContent = latest;
                pump();
            }
        };
    }

    function clearEmpty() {
        $("emptyState")?.classList.add("hidden");
    }

    function renderConversation() {
        const element = messagesElement();
        element.querySelectorAll(".message, .notice").forEach(o => o.remove());
        $("emptyState").classList.toggle("hidden", state.conversation.length > 0);
        //One request renders the whole conversation; each message then finds its HTML in the cache.
        markdownHtml(state.conversation.filter(m => m.role !== "tool").map(m => messageText(m))).catch(() => { /* rendered one by one */ });
        for (const message of state.conversation) renderMessage(message);
    }

    function isSummary(message) {
        return message.role === "system" && (message.content || "").startsWith(SUMMARY_HEADER);
    }

    function messageText(message) {
        return isSummary(message) ? message.content.slice(SUMMARY_HEADER.length).trim() : (message.content || "");
    }

    function messageShell(role, label) {
        clearEmpty();
        const wrapper = document.createElement("div");
        wrapper.className = `message ${role}`;
        const roleLabel = document.createElement("div");
        roleLabel.className = "role";
        roleLabel.textContent = label || role;
        wrapper.appendChild(roleLabel);
        messagesElement().appendChild(wrapper);
        return wrapper;
    }

    function renderMessage(message) {
        if (message.role === "assistant") {
            const view = createAssistantView();
            view.finish(message, null, null, null);
            return;
        }
        const label = message.role === "tool" ? `tool result · ${message.name ?? ""}` : isSummary(message) ? "conversation summary" : message.role;
        const wrapper = messageShell(message.role, label);
        const bubble = document.createElement("div");
        bubble.className = "bubble";
        //Tool results are data (file contents, listings), so they stay plain text.
        if (message.role === "tool") bubble.textContent = message.content;
        else markdownView(bubble).set(messageText(message));
        wrapper.appendChild(bubble);
        scrollToBottom(true);
    }

    function createAssistantView() {
        let wrapper = messageShell("assistant");
        const reasoning = document.createElement("details");
        reasoning.className = "reasoning hidden";
        reasoning.innerHTML = "<summary>Reasoning</summary><div class=\"text\"></div>";
        const bubble = document.createElement("div");
        bubble.className = "bubble cursor";
        const calls = document.createElement("div");
        const stats = document.createElement("div");
        stats.className = "stats";
        wrapper.append(reasoning, bubble, calls, stats);
        const content = markdownView(bubble);
        const startedAt = performance.now();

        function draw(message) {
            const thinking = message.reasoning_content || "";
            reasoning.classList.toggle("hidden", !thinking);
            reasoning.querySelector(".text").textContent = thinking;
            if (thinking && !message.content && !reasoning.dataset.touched) reasoning.open = true;
            reasoning.querySelector("summary").textContent = `Reasoning (${thinking.length.toLocaleString()} chars)`;
            content.set(message.content);
            bubble.classList.toggle("hidden", !message.content && (thinking || message.tool_calls?.length) && !bubble.classList.contains("cursor"));
            calls.innerHTML = "";
            for (const call of message.tool_calls || []) {
                const element = document.createElement("div");
                element.className = "tool-call";
                let args = call.function.arguments;
                try { args = JSON.stringify(JSON.parse(args), null, 2); } catch { /* show as is */ }
                element.innerHTML = "<span class=\"name\"></span><span class=\"args\"></span>";
                element.querySelector(".name").textContent = `→ ${call.function.name}`;
                element.querySelector(".args").textContent = ` ${args}`;
                calls.appendChild(element);
            }
            scrollToBottom(false);
        }

        reasoning.addEventListener("toggle", () => { reasoning.dataset.touched = "1"; });

        return {
            update: draw,
            finish(message, finishReason, usage, timings) {
                bubble.classList.remove("cursor");
                if (message.content && reasoning.open && !reasoning.dataset.touched) reasoning.open = false;
                draw(message);
                if (!message.content && !(message.tool_calls?.length)) {
                    bubble.classList.remove("hidden");
                    content.set(message.reasoning_content ? "(no answer after the reasoning)" : "(empty)");
                    bubble.classList.add("muted");
                }
                const parts = [];
                if (finishReason) parts.push(`finish: ${finishReason}`);
                if (usage) {
                    parts.push(`${usage.prompt_tokens} prompt + ${usage.completion_tokens} completion tokens`);
                    const reasoningTokens = usage.completion_tokens_details?.reasoning_tokens;
                    if (reasoningTokens) parts.push(`${reasoningTokens} reasoning`);
                }
                if (timings) parts.push(`${timings.tokens_per_second} tok/s`, `first token ${Math.round(timings.prompt_ms)} ms`);
                if (finishReason) parts.push(`${((performance.now() - startedAt) / 1000).toFixed(1)} s`);
                if (finishReason === "length") parts.push("⚠ hit max tokens");
                stats.textContent = parts.join(" · ");
                if (finishReason && $("responseFormat").value !== "text" && message.content && !message.tool_calls?.length) {
                    try { JSON.parse(message.content); stats.textContent += " · valid JSON ✓"; }
                    catch { stats.textContent += " · ⚠ not valid JSON"; }
                }
            },
            // After a compaction re-render, move this (in-progress) reply back to the end.
            reattach() { messagesElement().appendChild(wrapper); }
        };
    }

    function addNotice(text) {
        clearEmpty();
        const element = document.createElement("div");
        element.className = "notice";
        element.textContent = text;
        messagesElement().appendChild(element);
        scrollToBottom(true);
    }

    function addError(text) {
        clearEmpty();
        const wrapper = messageShell("error", "error");
        const bubble = document.createElement("div");
        bubble.className = "bubble error";
        bubble.textContent = text;
        wrapper.appendChild(bubble);
        scrollToBottom(true);
    }

    function setStatus(text) { $("status").textContent = text || ""; }

    function setBusy(busy) {
        state.busy = busy;
        $("sendButton").disabled = busy;
        $("stopButton").classList.toggle("hidden", !busy);
        $("compactNow").disabled = busy;
        setStatus(busy ? "Generating…" : "");
    }

    function updateContextMeter() {
        const model = currentModel();
        if (!model || state.lastPromptTokens == null) {
            $("contextBar").style.width = "0";
            $("contextText").textContent = model ? `0 / ${model.info.context_length.toLocaleString()} tokens` : "–";
            return;
        }
        const fraction = Math.min(1, state.lastPromptTokens / model.info.context_length);
        $("contextBar").style.width = `${(fraction * 100).toFixed(1)}%`;
        $("contextBar").classList.toggle("high", fraction >= (Number($("compactThreshold").value) || 0.75));
        $("contextText").textContent = `${state.lastPromptTokens.toLocaleString()} / ${model.info.context_length.toLocaleString()} tokens (${(fraction * 100).toFixed(1)}%)`;
    }

    async function refreshModels() {
        try {
            state.models = await api("GET", "/api/models");
            renderModelMeta();
        } catch { /* not important */ }
    }

    // ---------------------------------------------------------------- Context actions

    async function compactNow() {
        const model = currentModel();
        if (!model || state.conversation.length === 0) return;
        setBusy(true);
        setStatus("Compacting…");
        try {
            const info = await api("POST", "/v1/context/compact", {
                model: model.profile.id,
                messages: outgoingMessages(),
                max_tokens: Number($("maxTokens").value) || undefined,
                compaction: compactionOptions()
            });
            applyCompaction(info);
            state.lastPromptTokens = info.tokens_after;
            updateContextMeter();
        } catch (error) {
            addError(error.message);
        } finally {
            setBusy(false);
        }
    }

    async function countTokens() {
        const model = currentModel();
        if (!model) return;
        try {
            const result = await api("POST", "/v1/context/tokens", { model: model.profile.id, messages: outgoingMessages() });
            state.lastPromptTokens = result.prompt_tokens;
            updateContextMeter();
        } catch (error) {
            addError(error.message);
        }
    }

    // ---------------------------------------------------------------- System prompt quick edit (sidebar)

    async function saveSystemPrompt(asNew) {
        const content = $("systemPrompt").value.trim();
        if (!content) return;
        const id = Number($("systemPromptSelect").value);
        const existing = state.systemPrompts.find(o => o.id === id);
        try {
            if (asNew || !existing) {
                const name = prompt("Name for the new system prompt:");
                if (!name) return;
                const created = await api("POST", "/api/system-prompts", { name, description: "", content });
                state.systemPrompts = await api("GET", "/api/system-prompts");
                fillPromptSelects();
                $("systemPromptSelect").value = created.id;
            } else {
                await api("PUT", `/api/system-prompts/${existing.id}`, { ...existing, content });
                state.systemPrompts = await api("GET", "/api/system-prompts");
                fillPromptSelects();
                $("systemPromptSelect").value = existing.id;
            }
            setStatus("Saved.");
        } catch (error) {
            addError(error.message);
        }
    }

    async function deleteSystemPrompt() {
        const id = Number($("systemPromptSelect").value);
        const existing = state.systemPrompts.find(o => o.id === id);
        if (!existing || !confirm(`Delete the system prompt "${existing.name}"?`)) return;
        await api("DELETE", `/api/system-prompts/${id}`);
        state.systemPrompts = await api("GET", "/api/system-prompts");
        fillPromptSelects();
        $("systemPromptSelect").value = "";
        onSystemPromptSelected();
    }

    // ---------------------------------------------------------------- Admin dialog

    const admin = {
        systemId: null,
        compactionId: null,
        modelId: null,

        async open() {
            await loadAll();
            this.renderSystem();
            this.renderCompaction();
            this.renderModels();
            this.renderSettings();
            $("admin").showModal();
        },

        renderList(listId, items, selectedId, label, onSelect) {
            const list = $(listId);
            list.innerHTML = "";
            for (const item of items) {
                const li = document.createElement("li");
                li.className = item.id === selectedId ? "active" : "";
                li.innerHTML = "<strong></strong><span class=\"muted small\"></span>";
                li.querySelector("strong").textContent = label(item);
                li.querySelector(".small").textContent = item.description || item.status || "";
                li.addEventListener("click", () => onSelect(item));
                list.appendChild(li);
            }
        },

        renderSystem() {
            this.renderList("systemList", state.systemPrompts, this.systemId, o => o.name, item => { this.systemId = item.id; this.renderSystem(); });
            const item = state.systemPrompts.find(o => o.id === this.systemId);
            $("spName").value = item?.name ?? "";
            $("spDescription").value = item?.description ?? "";
            $("spContent").value = item?.content ?? "";
        },

        async saveSystem() {
            const body = { name: $("spName").value, description: $("spDescription").value, content: $("spContent").value };
            try {
                const saved = this.systemId
                    ? await api("PUT", `/api/system-prompts/${this.systemId}`, body)
                    : await api("POST", "/api/system-prompts", body);
                this.systemId = saved.id;
                state.systemPrompts = await api("GET", "/api/system-prompts");
                this.renderSystem();
                fillPromptSelects();
            } catch (error) { alert(error.message); }
        },

        renderCompaction() {
            this.renderList("compactionList", state.compactionPrompts, this.compactionId, o => o.name, item => { this.compactionId = item.id; this.renderCompaction(); });
            const item = state.compactionPrompts.find(o => o.id === this.compactionId);
            $("cpName").value = item?.name ?? "";
            $("cpDescription").value = item?.description ?? "";
            $("cpSystem").value = item?.system_prompt ?? "";
            $("cpTemplate").value = item?.instruction_template ?? "{previous_summary}<transcript>\n{transcript}\n</transcript>";
        },

        async saveCompaction() {
            const body = {
                name: $("cpName").value, description: $("cpDescription").value,
                system_prompt: $("cpSystem").value, instruction_template: $("cpTemplate").value
            };
            try {
                const saved = this.compactionId
                    ? await api("PUT", `/api/compaction-prompts/${this.compactionId}`, body)
                    : await api("POST", "/api/compaction-prompts", body);
                this.compactionId = saved.id;
                state.compactionPrompts = await api("GET", "/api/compaction-prompts");
                this.renderCompaction();
                fillPromptSelects();
            } catch (error) { alert(error.message); }
        },

        renderModels() {
            const items = state.models.map(o => ({ id: o.profile.id, description: o.info.available ? (o.info.loaded ? "loaded" : "ready") : "unavailable" }));
            this.renderList("modelList", items, this.modelId, o => o.id, item => { this.modelId = item.id; this.renderModels(); });
            const editor = $("modelEditor");
            editor.innerHTML = "";
            const model = state.models.find(o => o.profile.id === this.modelId);
            if (!model) {
                editor.innerHTML = "<p class=\"muted\">Pick a model. Its path, variant, prompt format and default settings are stored in the database.</p>";
                return;
            }
            const p = model.profile;
            const fields = [
                ["display_name", "Display name", "text"],
                ["description", "Description (what the model is for)", "textarea"],
                ["path", "Folder", "text"],
                ["variant", "Variant (sub folder with genai_config.json, or onnx file; empty = automatic)", "text"],
                ["chat_format", "Prompt format", state.formats.chat_formats],
                ["reasoning_mode", "Reasoning", ["None", "Toggle", "Always"]],
                ["tool_format", "Tool calling", state.formats.tool_formats],
                ["context_length", "Context length (tokens)", "number"],
                ["default_max_tokens", "Default max tokens", "number"],
                ["temperature", "Temperature", "number"],
                ["top_p", "Top P", "number"],
                ["top_k", "Top K", "number"],
                ["repetition_penalty", "Repetition penalty", "number"],
                ["system_prompt_id", "Default system prompt", [["", "(none)"], ...state.systemPrompts.map(o => [String(o.id), o.name])]],
                ["compaction_prompt_id", "Compaction prompt", [["", "(first)"], ...state.compactionPrompts.map(o => [String(o.id), o.name])]],
                ["sort_order", "Sort order", "number"],
                ["is_enabled", "Enabled", "checkbox"]
            ];
            const status = document.createElement("div");
            status.className = "muted small";
            status.textContent = `Status: ${model.info.status}`;
            editor.appendChild(status);
            for (const [key, label, type] of fields) {
                const wrapper = document.createElement("label");
                wrapper.className = type === "checkbox" ? "check" : "field";
                let input;
                if (Array.isArray(type)) {
                    input = document.createElement("select");
                    for (const option of type) {
                        const [value, text] = Array.isArray(option) ? option : [option, option];
                        input.add(new Option(text, value));
                    }
                    input.value = p[key] == null ? "" : String(p[key]);
                } else if (type === "textarea") {
                    input = document.createElement("textarea");
                    input.rows = 3;
                    input.value = p[key] ?? "";
                } else {
                    input = document.createElement("input");
                    input.type = type;
                    if (type === "checkbox") input.checked = !!p[key];
                    else input.value = p[key] ?? "";
                    if (type === "number") input.step = "any";
                }
                input.dataset.key = key;
                if (type === "checkbox") { wrapper.append(input, document.createTextNode(` ${label}`)); }
                else {
                    const span = document.createElement("span");
                    span.textContent = label;
                    wrapper.append(span, input);
                }
                editor.appendChild(wrapper);
            }
            const row = document.createElement("div");
            row.className = "row";
            const save = document.createElement("button");
            save.className = "primary";
            save.textContent = "Save";
            save.addEventListener("click", () => this.saveModel());
            row.appendChild(save);
            editor.appendChild(row);
        },

        async saveModel() {
            const model = state.models.find(o => o.profile.id === this.modelId);
            const body = { ...model.profile };
            for (const input of $("modelEditor").querySelectorAll("[data-key]")) {
                const key = input.dataset.key;
                if (input.type === "checkbox") body[key] = input.checked;
                else if (input.type === "number") body[key] = Number(input.value);
                else if (key.endsWith("_id")) body[key] = input.value === "" ? null : Number(input.value);
                else body[key] = input.value === "" && (key === "variant" || key === "description") ? null : input.value;
            }
            try {
                await api("PUT", `/api/models/${encodeURIComponent(this.modelId)}`, body);
                state.models = await api("GET", "/api/models");
                this.renderModels();
                fillModelSelect();
                applyModelDefaults();
            } catch (error) { alert(error.message); }
        },

        renderSettings() {
            const list = $("settingsList");
            list.innerHTML = "";
            for (const setting of state.settings) {
                const row = document.createElement("div");
                row.className = "setting";
                row.innerHTML = "<div><strong></strong><div class=\"muted small\"></div></div><input /><button type=\"button\">Save</button>";
                row.querySelector("strong").textContent = setting.name;
                row.querySelector(".small").textContent = setting.description;
                const input = row.querySelector("input");
                input.value = setting.value;
                row.querySelector("button").addEventListener("click", async () => {
                    try {
                        await api("PUT", `/api/settings/${encodeURIComponent(setting.name)}`, { name: setting.name, value: input.value });
                        state.settings = await api("GET", "/api/settings");
                        this.renderSettings();
                    } catch (error) { alert(error.message); }
                });
                list.appendChild(row);
            }
        }
    };

    // ---------------------------------------------------------------- Wiring

    function wire() {
        $("model").addEventListener("change", () => { state.lastPromptTokens = null; applyModelDefaults(); });
        //The chat's workspace folder; remembered so a reload keeps it.
        $("workspace").value = localStorage.getItem("localai.workspace") ?? "";
        $("workspace").addEventListener("change", () => localStorage.setItem("localai.workspace", $("workspace").value.trim()));
        $("temperature").addEventListener("input", updateRangeLabels);
        $("topP").addEventListener("input", updateRangeLabels);
        $("systemPromptSelect").addEventListener("change", onSystemPromptSelected);
        $("saveSystemPrompt").addEventListener("click", () => saveSystemPrompt(false));
        $("newSystemPrompt").addEventListener("click", () => saveSystemPrompt(true));
        $("deleteSystemPrompt").addEventListener("click", deleteSystemPrompt);
        $("responseFormat").addEventListener("change", () => $("jsonSchema").classList.toggle("hidden", $("responseFormat").value !== "json_schema"));
        $("compactNow").addEventListener("click", compactNow);
        $("countTokens").addEventListener("click", countTokens);
        $("compactThreshold").addEventListener("change", updateContextMeter);

        $("loadModel").addEventListener("click", async () => {
            const model = currentModel();
            setStatus(`Loading ${model.profile.id}…`);
            try {
                const result = await api("POST", `/api/models/${encodeURIComponent(model.profile.id)}/load`);
                setStatus(`Loaded in ${result.load_seconds} s from ${result.source}.`);
            } catch (error) { addError(error.message); setStatus(""); }
            refreshModels();
        });
        $("unloadModel").addEventListener("click", async () => {
            await api("POST", `/api/models/${encodeURIComponent(currentModel().profile.id)}/unload`);
            refreshModels();
        });

        $("composer").addEventListener("submit", event => {
            event.preventDefault();
            if (state.busy) return;
            const text = $("input").value.trim();
            if (!text) return;
            $("input").value = "";
            send(text);
        });
        $("input").addEventListener("keydown", event => {
            if (event.key === "Enter" && !event.shiftKey) {
                event.preventDefault();
                $("composer").requestSubmit();
            }
        });
        $("stopButton").addEventListener("click", () => state.abort?.abort());
        $("clearChat").addEventListener("click", () => {
            state.conversation = [];
            state.lastPromptTokens = null;
            renderConversation();
            updateContextMeter();
        });
        $("exportChat").addEventListener("click", async () => {
            await navigator.clipboard.writeText(JSON.stringify(outgoingMessages(), null, 2));
            setStatus("Copied the messages as JSON.");
        });
        $("toggleSidebar").addEventListener("click", () => $("sidebar").classList.toggle("open"));

        // Admin dialog.
        $("openAdmin").addEventListener("click", () => admin.open().catch(e => addError(e.message)));
        for (const tab of document.querySelectorAll(".tabs button")) {
            tab.addEventListener("click", () => {
                document.querySelectorAll(".tabs button").forEach(o => o.classList.toggle("active", o === tab));
                document.querySelectorAll("#admin .tab").forEach(o => o.classList.toggle("hidden", o.id !== tab.dataset.tab));
            });
        }
        $("spSave").addEventListener("click", () => admin.saveSystem());
        $("spNew").addEventListener("click", () => { admin.systemId = null; admin.renderSystem(); });
        $("spDelete").addEventListener("click", async () => {
            if (!admin.systemId || !confirm("Delete this system prompt?")) return;
            await api("DELETE", `/api/system-prompts/${admin.systemId}`);
            admin.systemId = null;
            state.systemPrompts = await api("GET", "/api/system-prompts");
            admin.renderSystem();
            fillPromptSelects();
        });
        $("cpSave").addEventListener("click", () => admin.saveCompaction());
        $("cpNew").addEventListener("click", () => { admin.compactionId = null; admin.renderCompaction(); });
        $("cpDelete").addEventListener("click", async () => {
            if (!admin.compactionId || !confirm("Delete this compaction prompt?")) return;
            await api("DELETE", `/api/compaction-prompts/${admin.compactionId}`);
            admin.compactionId = null;
            state.compactionPrompts = await api("GET", "/api/compaction-prompts");
            admin.renderCompaction();
            fillPromptSelects();
        });
    }

    async function start() {
        wire();
        try {
            await loadAll();
            fillModelSelect();
            fillPromptSelects();
            applyModelDefaults();
        } catch (error) {
            addError(`Could not reach the server: ${error.message}`);
        }
    }

    start();
})();
