// A file handler, in a modal as Sonarr's connections (Settings › Connect, its Custom
// Script): the regex, and the commands in the rows of Sonarr's filter builder, run one
// after the other. Saving sends every handler: XG keeps them as one list.
import React, { useState } from 'react';
import { useSaveFileHandlers } from 'Api/hooks';
import { FileHandler, FileHandlerProcess } from 'Api/types';
import Alert from 'Components/Alert';
import FormInputHelpText from 'Components/Form/FormInputHelpText';
import FormLabel from 'Components/Form/FormLabel';
import FormRow from 'Components/Form/FormRow';
import TextInput from 'Components/Form/TextInput';
import Button from 'Components/Link/Button';
import IconButton from 'Components/Link/IconButton';
import SpinnerButton from 'Components/Link/SpinnerButton';
import Modal from 'Components/Modal/Modal';
import ModalBody from 'Components/Modal/ModalBody';
import ModalContent from 'Components/Modal/ModalContent';
import ModalFooter from 'Components/Modal/ModalFooter';
import ModalHeader from 'Components/Modal/ModalHeader';
import { icons, kinds, sizes } from 'Helpers/Props';
import translate from 'Utilities/String/translate';
import editStyles from './EditModal.module.css';
import styles from './EditFileHandlerModal.module.css';

// as XG caps them (FileHandlerUpdate.MaxProcesses)
const MAX_COMMANDS = 20;

interface Command {
  command: string;
  arguments: string;
}

const NEW_COMMAND: Command = { command: '', arguments: '' };

// The processes of a handler, a list linked by next; at most what XG takes, as a
// list that loops would never end
export function processesOf(handler: FileHandler | undefined) {
  const processes: FileHandlerProcess[] = [];

  for (let step = handler?.process; step && processes.length < MAX_COMMANDS; step = step.next) {
    processes.push(step);
  }

  return processes;
}

function handlerOf(regex: string, commands: Command[]): FileHandler {
  const process = commands.reduceRight<FileHandlerProcess | null>(
    (next, step) => ({ command: step.command.trim(), arguments: step.arguments.trim(), next }),
    null
  );

  return { regex, process };
}

interface EditFileHandlerModalContentProps {
  handlers: FileHandler[];
  // the one to edit; none: a new one
  index?: number;
  onModalClose: () => void;
  onDeletePress?: () => void;
}

function EditFileHandlerModalContent({ handlers, index, onModalClose, onDeletePress }: EditFileHandlerModalContentProps) {
  const save = useSaveFileHandlers();
  const handler = index === undefined ? undefined : handlers[index];
  const [regex, setRegex] = useState(handler?.regex ?? '');
  const [commands, setCommands] = useState<Command[]>(() => {
    const processes = processesOf(handler).map((p) => ({ command: p.command ?? '', arguments: p.arguments ?? '' }));

    return processes.length ? processes : [NEW_COMMAND];
  });
  // as Sonarr's required fields: marked once Save is pressed
  const [showErrors, setShowErrors] = useState(false);
  const [password, setPassword] = useState('');
  const isRegexMissing = !regex.trim();
  const isInvalid = isRegexMissing || !password || commands.some((c) => !c.command.trim() || !c.arguments.trim());

  const changeCommand = (row: number, change: Partial<Command>) => {
    if (save.isError) {
      save.reset();
    }
    setCommands(commands.map((c, i) => (i === row ? { ...c, ...change } : c)));
  };

  const handleSavePress = () => {
    if (isInvalid) {
      setShowErrors(true);

      return;
    }

    const next = [...handlers];
    const edited = handlerOf(regex, commands);

    if (index === undefined) {
      next.push(edited);
    } else {
      next[index] = edited;
    }

    save.mutate({ fileHandlers: next, password }, { onSuccess: onModalClose });
  };

  return (
    <ModalContent onModalClose={onModalClose}>
      <ModalHeader>{handler ? 'Edit File Handler' : 'Add File Handler'}</ModalHeader>

      <ModalBody className={editStyles.body}>
        {save.error ? (
          <Alert className={editStyles.error} kind={kinds.DANGER}>
            {save.error.message}
          </Alert>
        ) : null}

        <FormRow>
          <FormLabel name="regex" hasError={showErrors && isRegexMissing}>
            Full Path Regex
          </FormLabel>
          <FormInputHelpText text="The files it runs on: a .NET regular expression, without regard to case, matched against the full path, e.g. \.(rar|zip)$ or ^/downloads/tv/" />
          <div>
            <TextInput
              id="regex"
              name="regex"
              value={regex}
              hasError={showErrors && isRegexMissing}
              autoFocus={!handler}
              onChange={({ value }) => {
                if (save.isError) {
                  save.reset();
                }
                setRegex(value);
              }}
            />
            <FormInputHelpText text={showErrors && isRegexMissing ? 'Required' : undefined} isError={true} />
          </div>
        </FormRow>

        <div className={styles.label}>Commands</div>

        <div className={styles.bordered}>
          {commands.map((command, row) => (
            <div key={row} className={styles.filterRow}>
              <div className={styles.inputContainer}>
                <TextInput
                  name={`command${row}`}
                  value={command.command}
                  placeholder="Command, e.g. /usr/bin/unrar"
                  aria-label={`Command ${row + 1}`}
                  hasError={showErrors && !command.command.trim()}
                  onChange={({ value }) => changeCommand(row, { command: value })}
                />
              </div>

              <div className={styles.valueInputContainer}>
                <TextInput
                  name={`arguments${row}`}
                  value={command.arguments}
                  placeholder={'Arguments, e.g. x "%PATH%" "%FOLDER%/"'}
                  aria-label={`Arguments ${row + 1}`}
                  hasError={showErrors && !command.arguments.trim()}
                  onChange={({ value }) => changeCommand(row, { arguments: value })}
                />
              </div>

              <div className={styles.actionsContainer}>
                <IconButton
                  name={icons.SUBTRACT}
                  title={`Remove command ${row + 1}`}
                  aria-label={`Remove command ${row + 1}`}
                  isDisabled={commands.length === 1}
                  onPress={() => setCommands(commands.filter((_, i) => i !== row))}
                />

                <IconButton
                  name={icons.ADD}
                  title="Add a command"
                  aria-label="Add a command"
                  isDisabled={commands.length >= MAX_COMMANDS}
                  onPress={() => setCommands([...commands, NEW_COMMAND])}
                />
              </div>
            </div>
          ))}
        </div>

        <FormInputHelpText
          text={
            showErrors && commands.some((c) => !c.command.trim() || !c.arguments.trim())
              ? 'Every command needs its arguments: XG runs no command without them, nor the ones after it'
              : undefined
          }
          isError={true}
        />
        <FormInputHelpText text={'One after the other, the next one only when the one before exited with code 0. In the arguments %PATH% is the file\'s full path, %FOLDER% its folder, %FILE% its name, %FILENAME% the name without extension, %EXTENSION% the extension. Put each in double quotes: XG splits the arguments at spaces, and a folder may have them.'} />
        <FormInputHelpText
          text="XG runs the command as its own user, without a shell. The file name comes from the bot: never hand it to a shell (sh -c)."
          isWarning={true}
        />

        <FormRow>
          <FormLabel name="fileHandlerPassword">Password</FormLabel>
          <FormInputHelpText text="XG's web password: saving a file handler asks for it every time, also where the login is skipped" />
          <TextInput
            id="fileHandlerPassword"
            name="fileHandlerPassword"
            type="password"
            autoComplete="current-password"
            value={password}
            hasError={showErrors && !password}
            onChange={({ value }) => {
              if (save.isError) {
                save.reset();
              }
              setPassword(value);
            }}
          />
        </FormRow>
      </ModalBody>

      <ModalFooter>
        {handler ? (
          <Button className={editStyles.deleteButton} kind={kinds.DANGER} onPress={onDeletePress}>
            {translate('Delete')}
          </Button>
        ) : null}

        <Button onPress={onModalClose}>{translate('Cancel')}</Button>

        <SpinnerButton isSpinning={save.isPending} onPress={handleSavePress}>
          {translate('Save')}
        </SpinnerButton>
      </ModalFooter>
    </ModalContent>
  );
}

interface EditFileHandlerModalProps extends EditFileHandlerModalContentProps {
  isOpen: boolean;
}

function EditFileHandlerModal({ isOpen, onModalClose, ...otherProps }: EditFileHandlerModalProps) {
  return (
    <Modal size={sizes.LARGE} isOpen={isOpen} onModalClose={onModalClose}>
      <EditFileHandlerModalContent {...otherProps} onModalClose={onModalClose} />
    </Modal>
  );
}

export default EditFileHandlerModal;
