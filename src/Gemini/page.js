// Runs inside the Gemini page: puts questions into the chat and tells the program what happens to them.
//
//   program -> page   open       a card has opened, the answers already on the page are not its own
//                     ask        question, text, image: fill the question field;
//                                first, count: the numbers of its phrases
//                     point      number: the translation that has to stand out, 0 for none
//   page -> program   loaded     the page can take messages
//                     ready      hasImage, height: the user may send the question
//                     failed     reason: no-input, signed-out or no-text
//                     question   height: the field of a ready question has changed
//                     sent       the question has left
//                     answer     height, isWritten, words: the answer has changed
//                     silent     Gemini did not answer
//                     pointer    position within the page, from 0 to 1; number: the translation under it
//
// card.css draws every stage by data-stage of the page and shows only the answers marked with data-on-card.
(() => {
  'use strict';

  const FIELD_WAIT_MS = 25000;
  const IMAGE_WAIT_MS = 3500;
  const IMAGE_ATTEMPTS = 3;
  const LONGEST_ANSWER_MS = 90000;
  const NO_TEXT_AFTER_END_MS = 8000;
  const LOOK_PAUSE_MS = 100;
  const SEND_REPEAT_MS = 700;
  const MOST_SEND_REPEATS = 60;

  const FIELD = '.ql-editor[contenteditable=true]';
  const FIELD_AREA = 'input-container';
  const REMOVE_IMAGE = "button:is([aria-label*='remove attachment' i], [aria-label*='remove file' i])";
  const SEND = "button[aria-label*='send message' i]";
  const STOP = "button[aria-label^='stop' i]";
  const UPLOADING = FIELD_AREA + ' [role=progressbar]';
  const ANSWER = "[id^='model-response-message-content']";
  const ANSWER_ROW = '.conversation-container';
  const TITLE = '.markdown :is(h1, h2, h3, h4)';

  if (window !== window.top || location.hostname !== 'gemini.google.com') {
    return;
  }

  const program = window.chrome.webview;
  const find = selector => document.querySelector(selector);
  const findAll = selector => [...document.querySelectorAll(selector)];
  const pause = ms => new Promise(done => setTimeout(done, ms));

  // idle -> preparing -> ready -> waiting -> answering
  let stage = 'idle';
  let waitingTimer;
  let question = 0;
  let sentAt = 0;
  let endedAt = 0;
  let isStopSeen = false;
  let lastReport = '';

  // Answers given before the current question, and those that belong to the open card.
  const oldAnswers = new Set();
  let cardAnswers = [];

  // Phrases are numbered through the whole card: { first, count } of the question and of every answer.
  const NO_PHRASES = { first: 0, count: 0 };
  let askedPhrases = NO_PHRASES;
  const phrasesOf = new Map();

  // ----- messages -----

  // Keep selection, scrolling and clicks in WebView2. Only the glass needs a copy.
  let moveFrame = 0;
  let lastMove;
  function sendPointer(event, pressed) {
    if (!question || !innerWidth || !innerHeight) return;
    pointAt(0);
    program.postMessage({
      type: 'pointer', question, pressed, number: numberOf(event.target),
      x: event.clientX / innerWidth, y: event.clientY / innerHeight
    });
  }

  const observe = { capture: true, passive: true };
  function cancelMove() {
    if (moveFrame) cancelAnimationFrame(moveFrame);
    moveFrame = 0;
    lastMove = null;
  }

  window.addEventListener('pointerout', event => {
    if (!event.relatedTarget) cancelMove();
  }, observe);
  window.addEventListener('pointermove', event => {
    if (!question) return;
    lastMove = event;
    if (moveFrame) return;
    moveFrame = requestAnimationFrame(() => {
      moveFrame = 0;
      sendPointer(lastMove, false);
      lastMove = null;
    });
  }, observe);
  window.addEventListener('pointerdown', event => {
    if (event.button !== 0) return;
    cancelMove();
    sendPointer(event, true);
  }, observe);

  function report(type, details) {
    const message = { type, question, ...details };
    const text = JSON.stringify(message);
    if (text !== lastReport) {
      lastReport = text;
      program.postMessage(message);
    }
  }

  program.addEventListener('message', ({ data }) => {
    if (data.type === 'open') {
      openCard();
    } else if (data.type === 'ask') {
      ask(data);
    } else if (data.type === 'point') {
      pointAt(data.number);
    }
  });

  function setStage(next) {
    clearInterval(waitingTimer);
    if (next === 'waiting') waitingTimer = setInterval(look, 1000);
    stage = next;
    document.documentElement.dataset.stage = stage;
  }

  function openCard() {
    cancelMove();
    question = 0;
    cardAnswers = [];
    phrasesOf.clear();
    pointAt(0);
    findAll('[data-on-card]').forEach(x => delete x.dataset.onCard);
    setStage('idle');
  }

  // ----- preparing a question -----

  async function ask(request) {
    cancelMove();
    question = request.question;
    setStage('preparing');
    const isCurrent = () => question === request.question;

    const field = await waitFor(() => find(FIELD), FIELD_WAIT_MS);
    if (!isCurrent()) {
      return;
    }
    // Without signing in Gemini does not accept pictures.
    if (isSignedOut() || !field) {
      report('failed', { reason: isSignedOut() ? 'signed-out' : 'no-input' });
      return;
    }

    await buttonsAreCalm();
    const hasImage = await attachImage(toFile(request.image), isCurrent);
    if (!isCurrent()) {
      return;
    }
    replaceText(field, request.text);
    if (!hasText(field)) {
      report('failed', { reason: 'no-text' });
      return;
    }

    rememberOldAnswers();
    askedPhrases = { first: request.first, count: request.count };
    const isNumbered = request.first + request.count > 2;
    document.documentElement.toggleAttribute('data-numbered', isNumbered);
    setStage('ready');
    report('ready', { hasImage, height: fieldHeight() });
  }

  function isSignedOut() {
    return findAll('a, button').some(x => (x.ariaLabel || x.textContent).trim().toLowerCase() === 'sign in');
  }

  // The field appears a little before the page can accept pictures.
  async function buttonsAreCalm() {
    let count = -1;
    while (count !== findAll('button').length) {
      count = findAll('button').length;
      await pause(150);
    }
  }

  function toFile(base64) {
    const bytes = Uint8Array.from(atob(base64), x => x.charCodeAt(0));
    return new File([bytes], 'screen.jpg', { type: 'image/jpeg' });
  }

  // An unsent question leaves its picture in the field, and there must be only one.
  async function attachImage(file, isCurrent) {
    findAll(REMOVE_IMAGE).forEach(x => x.click());
    await waitFor(() => !find(REMOVE_IMAGE), 1000);
    for (let attempt = 0; attempt < IMAGE_ATTEMPTS && isCurrent(); attempt++) {
      paste(file);
      if (await waitFor(() => find(REMOVE_IMAGE), IMAGE_WAIT_MS)) {
        return true;
      }
    }
    return false;
  }

  function paste(file) {
    const clipboardData = new DataTransfer();
    clipboardData.items.add(file);
    find(FIELD).dispatchEvent(new ClipboardEvent('paste', { clipboardData, bubbles: true, cancelable: true }));
  }

  function replaceText(field, text) {
    field.focus();
    document.execCommand('selectAll');
    document.execCommand('insertText', false, text);
  }

  // ----- sending -----

  // Gemini ignores Enter while the picture is uploading, so the user's Enter is repeated until the question leaves.
  // Nothing is ever sent unless the user pressed Enter or clicked the button.
  async function sendForUser() {
    const sending = question;
    for (let i = 0; i < MOST_SEND_REPEATS; i++) {
      await pause(i === 0 ? 250 : SEND_REPEAT_MS);
      if (stage !== 'ready' || question !== sending) {
        return;
      }
      if (!find(UPLOADING)) {
        find(SEND)?.click();
      }
    }
  }

  window.addEventListener('keydown', event => {
    const isEnter = event.key === 'Enter' && !event.shiftKey && !event.repeat;
    if (isEnter && event.isTrusted && stage === 'ready') {
      sendForUser();
    }
  }, true);

  window.addEventListener('click', event => {
    if (event.isTrusted && stage === 'ready' && event.target.closest(SEND)) {
      sendForUser();
    }
  }, true);

  // ----- watching the question and its answer -----

  function look() {
    if (stage === 'ready') {
      watchQuestion();
    } else if (stage === 'waiting') {
      watchWaiting();
    } else if (stage === 'answering') {
      watchAnswer();
    }
  }

  function watchQuestion() {
    if (hasQuestionLeft()) {
      startWaiting();
      report('sent');
    } else {
      rememberOldAnswers();
      report('question', { height: fieldHeight() });
    }
  }

  function hasQuestionLeft() {
    return !find(REMOVE_IMAGE) && !hasText(find(FIELD));
  }

  function startWaiting() {
    sentAt = Date.now();
    endedAt = 0;
    isStopSeen = false;
    setStage('waiting');
  }

  function watchWaiting() {
    watchStopButton();
    const newest = findAll(ANSWER).pop();
    if (newest && !oldAnswers.has(newest.id) && hasText(newest)) {
      oldAnswers.add(newest.id);
      cardAnswers.push(newest.id);
      phrasesOf.set(newest.id, askedPhrases);
      askedPhrases = NO_PHRASES;
      setStage('answering');
      watchAnswer();
    } else if (hasTakenTooLong()) {
      setStage('idle');
      report('silent');
    }
  }

  // "Stop" is shown exactly while the answer is being written.
  function watchStopButton() {
    const isWriting = find(STOP) !== null;
    if (isStopSeen && !isWriting && endedAt === 0) {
      endedAt = Date.now();
    }
    isStopSeen ||= isWriting;
  }

  function hasTakenTooLong() {
    return Date.now() - sentAt > LONGEST_ANSWER_MS
      || (endedAt > 0 && Date.now() - endedAt > NO_TEXT_AFTER_END_MS);
  }

  function watchAnswer() {
    watchStopButton();
    if (hasFollowUpQuestion()) {
      startWaiting();
      return;
    }
    const answers = answersOnCard();
    answers.forEach(x => x.closest(ANSWER_ROW).dataset.onCard = '');
    if (answers.length > 0) {
      const titles = numberAnswers();
      report('answer', {
        height: answersHeight(answers),
        isWritten: endedAt > 0 || !isStopSeen,
        words: titles.map(x => wordUnder(x.element)).filter(x => x !== '')
      });
    }
  }

  function answersOnCard() {
    return cardAnswers.map(id => document.getElementById(id)).filter(x => x !== null);
  }

  // The user has typed one more question right on the card.
  function hasFollowUpQuestion() {
    const lastRow = findAll(ANSWER_ROW).pop();
    return lastRow !== undefined && find(STOP) !== null
      && !lastRow.contains(document.getElementById(cardAnswers[cardAnswers.length - 1]));
  }

  function rememberOldAnswers() {
    findAll(ANSWER).forEach(x => oldAnswers.add(x.id));
  }

  // ----- measuring -----

  function fieldHeight() {
    return Math.ceil(find(FIELD_AREA).offsetHeight) + 12;
  }

  function answersHeight(answers) {
    const rows = answers.map(x => x.closest(ANSWER_ROW).getBoundingClientRect());
    return Math.ceil(rows[rows.length - 1].bottom - rows[0].top + find(FIELD_AREA).offsetHeight) + 8;
  }

  // ----- numbers of translations: the same as on the words on the screen -----

  function numberAnswers() {
    const titles = answersOnCard().flatMap(numberTitles);
    hideWrittenNumbers(titles);
    showPointed();
    return titles;
  }

  // Gemini writes "2. translation". If it has forgotten the number, the order tells it.
  function numberTitles(answer) {
    const { first, count } = phrasesOf.get(answer.id);
    return [...answer.querySelectorAll(TITLE)].map((element, index) => {
      const text = firstTextIn(element);
      const written = text?.data.match(/^\s*(\d+)[.)]\s*/);
      const isAsked = written && +written[1] >= first && +written[1] < first + count;
      const number = isAsked ? +written[1] : index < count ? first + index : 0;
      if (number > 0) {
        element.dataset.number = number;
      }
      return { element, writtenNumber: isAsked ? rangeOf(text, written[0].length) : null };
    });
  }

  // The badge from card.css takes the place of the number written by Gemini.
  function hideWrittenNumbers(titles) {
    if (!document.documentElement.hasAttribute('data-numbered')) {
      return;
    }
    const written = titles.filter(x => x.writtenNumber);
    written.forEach(x => {
      x.element.style.setProperty('--written-width', x.writtenNumber.getBoundingClientRect().width + 'px');
    });
    CSS.highlights.set('written-number', new Highlight(...written.map(x => x.writtenNumber)));
  }

  function rangeOf(text, length) {
    const range = document.createRange();
    range.setStart(text, 0);
    range.setEnd(text, length);
    return range;
  }

  function numberOf(element) {
    let block = element.closest('.markdown > *');
    while (block && !block.dataset.number) {
      block = block.previousElementSibling;
    }
    return block ? +block.dataset.number : 0;
  }

  let pointed = 0;

  // One translation stands out and comes into view, the others fade.
  function pointAt(number) {
    if (number !== pointed) {
      pointed = number;
      showPointed();
      find('[data-pointed]')?.scrollIntoView({ block: 'nearest', behavior: 'smooth' });
    }
  }

  function showPointed() {
    const title = find(`[data-on-card] [data-number='${pointed}']`);
    document.documentElement.toggleAttribute('data-pointing', title !== null);
    findAll('[data-pointed]').forEach(x => delete x.dataset.pointed);
    for (let block = title; block && (block === title || !block.dataset.number); block = block.nextElementSibling) {
      block.dataset.pointed = '';
    }
  }

  // The paragraph after a translation starts with the English word: "lamb [læm]".
  function wordUnder(title) {
    const text = title.nextElementSibling && firstTextIn(title.nextElementSibling);
    return text ? text.data.split(/[\[→]/)[0].trim() : '';
  }

  function firstTextIn(element) {
    const texts = document.createTreeWalker(element, NodeFilter.SHOW_TEXT);
    while (texts.nextNode()) {
      if (texts.currentNode.data.trim() !== '') {
        return texts.currentNode;
      }
    }
    return null;
  }

  // ----- helpers -----

  function hasText(element) {
    return element !== null && element.textContent.trim() !== '';
  }

  async function waitFor(check, longestMs) {
    const startedAt = Date.now();
    while (Date.now() - startedAt < longestMs) {
      const result = check();
      if (result) {
        return result;
      }
      await pause(30);
    }
    return null;
  }

  let isLookPlanned = false;

  function lookSoon() {
    if (!isLookPlanned) {
      isLookPlanned = true;
      setTimeout(() => {
        isLookPlanned = false;
        look();
      }, LOOK_PAUSE_MS);
    }
  }

  // The moment a question leaves is drawn at once, everything else can wait a little.
  function onPageChange() {
    if (stage === 'ready') {
      look();
    } else if (stage !== 'idle') {
      lookSoon();
    }
  }

  // Gemini rebuilds the titles while it writes: they get their numbers back before they are drawn.
  function onContentChange() {
    if (stage === 'answering') {
      numberAnswers();
    }
    onPageChange();
  }

  document.addEventListener('DOMContentLoaded', () => {
    setStage('idle');
    new MutationObserver(onContentChange).observe(document.body, {
      childList: true, subtree: true, characterData: true, attributeFilter: ['aria-label']
    });
    window.addEventListener('scroll', onPageChange, true);
    window.addEventListener('resize', onPageChange);
    report('loaded');
  });
})();
